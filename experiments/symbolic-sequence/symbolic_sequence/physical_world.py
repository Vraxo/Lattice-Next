"""Mutable entity properties and containment for symbolic action reasoning."""

from __future__ import annotations


class PhysicalWorld:
    """Track direct containment and apply identity-preserving transfers.

    Each item has at most one immediate container. Containers may themselves
    be contained, so moving a container preserves everything inside it.
    """

    def __init__(self) -> None:
        self._container_by_item: dict[str, str] = {}
        self._properties: dict[tuple[str, str], str] = {}
        self._quantities: dict[tuple[str, str], int] = {}

    def contain(self, container: str, item: str) -> bool:
        """Assert that an item is directly inside a container."""
        self._validate_entity(container)
        self._validate_entity(item)
        if container == item or self._would_create_cycle(item, container):
            return False

        current = self._container_by_item.get(item)
        if current is not None and current != container:
            return False

        self._container_by_item[item] = container
        return True

    def transfer(self, item: str, destination: str) -> bool:
        """Move an existing item to another container without changing identity."""
        self._validate_entity(item)
        self._validate_entity(destination)
        source = self._container_by_item.get(item)
        if source is None or source == destination:
            return False
        if self._would_create_cycle(item, destination):
            return False

        self._container_by_item[item] = destination
        return True

    def put(self, item: str, destination: str) -> bool:
        """Place an uncontained item or move a contained item into a destination."""
        self._validate_entity(item)
        self._validate_entity(destination)
        if self._container_by_item.get(item) is None:
            return self.contain(destination, item)
        return self.transfer(item, destination)

    def remove(self, item: str, source: str) -> bool:
        """Remove an item from a known immediate container."""
        self._validate_entity(item)
        self._validate_entity(source)
        if self._container_by_item.get(item) != source:
            return False
        del self._container_by_item[item]
        return True

    def set_quantity(self, container: str, item: str, quantity: int) -> bool:
        """Set a positive count of an item type in a container."""
        self._validate_entity(container)
        self._validate_entity(item)
        if isinstance(quantity, bool) or not isinstance(quantity, int) or quantity < 1:
            return False
        self._quantities[(container, item)] = quantity
        return True

    def add_quantity(self, container: str, item: str, quantity: int) -> bool:
        """Add a positive count of an item type to a container."""
        self._validate_entity(container)
        self._validate_entity(item)
        if isinstance(quantity, bool) or not isinstance(quantity, int) or quantity < 1:
            return False
        key = (container, item)
        self._quantities[key] = self._quantities.get(key, 0) + quantity
        return True

    def remove_quantity(self, container: str, item: str, quantity: int) -> bool:
        """Remove a count from a container without allowing negative quantities."""
        self._validate_entity(container)
        self._validate_entity(item)
        if isinstance(quantity, bool) or not isinstance(quantity, int) or quantity < 1:
            return False
        key = (container, item)
        current = self._quantities.get(key)
        if current is None or current < quantity:
            return False
        remaining = current - quantity
        if remaining == 0:
            del self._quantities[key]
        else:
            self._quantities[key] = remaining
        return True

    def transfer_quantity(
        self,
        source: str,
        destination: str,
        item: str,
        quantity: int,
    ) -> bool:
        """Move a quantity atomically between containers."""
        self._validate_entity(source)
        self._validate_entity(destination)
        self._validate_entity(item)
        if source == destination or isinstance(quantity, bool) or not isinstance(quantity, int) or quantity < 1:
            return False

        source_key = (source, item)
        destination_key = (destination, item)
        available = self._quantities.get(source_key)
        if available is None or available < quantity:
            return False

        remaining = available - quantity
        if remaining == 0:
            del self._quantities[source_key]
        else:
            self._quantities[source_key] = remaining
        self._quantities[destination_key] = self._quantities.get(destination_key, 0) + quantity
        return True

    def quantity_in(self, container: str, item: str) -> int | None:
        """Return the known quantity of an item type in a container."""
        self._validate_entity(container)
        self._validate_entity(item)
        return self._quantities.get((container, item))

    def set_property(self, entity: str, property_name: str, value: str) -> None:
        """Set an entity property to a symbolic value."""
        self._validate_entity(entity)
        self._validate_entity(property_name)
        self._validate_entity(value)
        self._properties[(entity, property_name)] = value

    def property_value(self, entity: str, property_name: str) -> str | None:
        """Return the current value of an entity property, if known."""
        self._validate_entity(entity)
        self._validate_entity(property_name)
        return self._properties.get((entity, property_name))

    def contents(
        self,
        container: str,
        *,
        recursive: bool = False,
    ) -> tuple[str, ...]:
        """Return direct contents, or every nested item, in stable order."""
        self._validate_entity(container)
        if recursive:
            all_items = {
                item
                for item in self._container_by_item
                if self.is_inside(item, container)
            }
            all_items.update(
                item
                for (parent, item), quantity in self._quantities.items()
                if quantity > 0 and (
                    parent == container or self.is_inside(parent, container)
                )
            )
            return tuple(sorted(all_items))
        direct_items = {
            item
            for item, parent in self._container_by_item.items()
            if parent == container
        }
        direct_items.update(
            item
            for (parent, item), quantity in self._quantities.items()
            if parent == container and quantity > 0
        )
        return tuple(sorted(direct_items))

    def is_inside(self, item: str, container: str) -> bool:
        """Return whether an item is directly or transitively inside a container."""
        self._validate_entity(item)
        self._validate_entity(container)
        current = self._container_by_item.get(item)
        visited: set[str] = set()
        while current is not None and current not in visited:
            if current == container:
                return True
            visited.add(current)
            current = self._container_by_item.get(current)
        return False

    def container_of(self, item: str) -> str | None:
        """Return an item's immediate container, if it has one."""
        self._validate_entity(item)
        return self._container_by_item.get(item)

    def _would_create_cycle(self, item: str, destination: str) -> bool:
        current: str | None = destination
        visited: set[str] = set()
        while current is not None and current not in visited:
            if current == item:
                return True
            visited.add(current)
            current = self._container_by_item.get(current)
        return False

    @staticmethod
    def _validate_entity(value: str) -> None:
        if not isinstance(value, str) or not value or any(character.isspace() for character in value):
            raise ValueError("Physical entity IDs must be non-empty single tokens.")
