"""Interaction-driven symbolic grounding from scenes and human pointing.

The learner receives no grammatical role names or event labels. It observes
entity state before and after an event, receives token-to-entity pointing from
the speaker, and asks the speaker to point to the word describing the change.
"""

from __future__ import annotations

from dataclasses import dataclass
import re
from typing import Iterable

_TOKEN_PATTERN = re.compile(r"[\w]+|[^\w\s]", re.UNICODE)


def tokenize(text: str) -> tuple[str, ...]:
    return tuple(token.casefold() for token in _TOKEN_PATTERN.findall(text))


@dataclass(frozen=True)
class EntityState:
    entity_id: str
    properties: tuple[tuple[str, str], ...]

    @classmethod
    def create(cls, entity_id: str, **properties: str) -> "EntityState":
        return cls(entity_id, tuple(sorted(properties.items())))


@dataclass(frozen=True)
class Scene:
    entities: tuple[EntityState, ...]

    @classmethod
    def create(cls, *entities: EntityState) -> "Scene":
        ids = [entity.entity_id for entity in entities]
        if len(ids) != len(set(ids)):
            raise ValueError("Scene entity IDs must be unique.")
        return cls(tuple(sorted(entities, key=lambda entity: entity.entity_id)))

    def entity_map(self) -> dict[str, EntityState]:
        return {entity.entity_id: entity for entity in self.entities}

    def changed_entities(self, other: "Scene") -> frozenset[str]:
        before = self.entity_map()
        after = other.entity_map()
        if before.keys() != after.keys():
            raise ValueError("Scenes must contain the same entities to compare.")
        return frozenset(
            entity_id for entity_id in before if before[entity_id] != after[entity_id]
        )


@dataclass(frozen=True)
class Interaction:
    utterance: str
    before: Scene
    after: Scene
    referents: tuple[tuple[int, str], ...]
    change_word_index: int

    @classmethod
    def create(
        cls,
        utterance: str,
        before: Scene,
        after: Scene,
        change_word_index: int,
        **referents: str,
    ) -> "Interaction":
        tokens = tokenize(utterance)
        if change_word_index < 0 or change_word_index >= len(tokens):
            raise ValueError("Change-word index is outside the utterance.")
        scene_ids = before.entity_map().keys()
        if scene_ids != after.entity_map().keys():
            raise ValueError("Before and after scenes must contain the same entities.")
        grounded: list[tuple[int, str]] = []
        for token_index, entity_id in referents.items():
            index = int(token_index)
            if index < 0 or index >= len(tokens):
                raise ValueError(f"Referent token index {index} is outside the utterance.")
            if entity_id not in scene_ids:
                raise ValueError(f"Unknown scene entity: {entity_id}")
            grounded.append((index, entity_id))
        if len({index for index, _ in grounded}) != len(grounded):
            raise ValueError("A token can refer to only one entity.")
        return cls(utterance, before, after, tuple(sorted(grounded)), change_word_index)

    def tokens(self) -> tuple[str, ...]:
        return tokenize(self.utterance)

    def referent_map(self) -> dict[int, str]:
        return dict(self.referents)


@dataclass(frozen=True)
class Construction:
    change_word: str
    pattern: tuple[str | None, ...]
    participant_positions: tuple[int, ...]
    changed_participant: int
    changed_properties: tuple[str, ...]

    def describe(self) -> str:
        return " ".join(
            f"<entity:{slot}>" if token is None else token
            for slot, token in enumerate(self.pattern)
        )


@dataclass(frozen=True)
class Interpretation:
    change_word: str
    participants: tuple[str, ...]
    changed_participant: int
    changed_properties: tuple[str, ...]


class InteractiveSymbolicLearner:
    """Learns a tiny construction from observable changes and pointing signals."""

    def __init__(self) -> None:
        self.constructions: list[Construction] = []
        self.pending: list[Interaction] = []
        self.lexicon: dict[int, dict[str, str]] = {}

    def observe(self, interaction: Interaction) -> bool:
        """Integrate an interaction; return True when a construction is learned."""
        if self._extend(interaction):
            return False

        for previous in self.pending:
            construction = self._generalize(previous, interaction)
            if construction is None:
                continue
            self._add_lexicon(previous, construction)
            self._add_lexicon(interaction, construction)
            self.constructions.append(construction)
            self.pending.remove(previous)
            return True

        self.pending.append(interaction)
        return False

    def interpret(self, utterance: str, before: Scene, after: Scene) -> Interpretation | None:
        tokens = tokenize(utterance)
        changed = before.changed_entities(after)
        matches: list[Interpretation] = []

        for construction in self.constructions:
            if len(tokens) != len(construction.pattern):
                continue
            participants: list[str] = []
            valid = True
            for index, (token, expected) in enumerate(zip(tokens, construction.pattern)):
                if expected is not None:
                    if token != expected:
                        valid = False
                        break
                    continue
                entity_id = self.lexicon.get(index, {}).get(token)
                if entity_id is None:
                    valid = False
                    break
                participants.append(entity_id)

            if not valid or len(participants) != len(construction.participant_positions):
                continue
            changed_entity = participants[construction.changed_participant]
            if changed != frozenset({changed_entity}):
                continue
            if self._changed_properties(before, after, changed_entity) != construction.changed_properties:
                continue
            matches.append(
                Interpretation(
                    construction.change_word,
                    tuple(participants),
                    construction.changed_participant,
                    construction.changed_properties,
                )
            )

        return matches[0] if len(matches) == 1 else None

    def _extend(self, interaction: Interaction) -> bool:
        tokens = interaction.tokens()
        referents = interaction.referent_map()
        changed = interaction.before.changed_entities(interaction.after)
        for construction in self.constructions:
            if len(tokens) != len(construction.pattern):
                continue
            if tokens[interaction.change_word_index] != construction.change_word:
                continue
            changed_entity = referents.get(
                construction.participant_positions[construction.changed_participant]
            )
            if changed != frozenset({changed_entity}):
                continue
            if self._changed_properties(
                interaction.before, interaction.after, changed_entity
            ) != construction.changed_properties:
                continue
            valid = True
            additions: list[tuple[int, str, str]] = []
            for index, expected in enumerate(construction.pattern):
                if expected is not None:
                    if tokens[index] != expected:
                        valid = False
                        break
                    continue
                entity_id = referents.get(index)
                if entity_id is None:
                    valid = False
                    break
                additions.append((index, tokens[index], entity_id))
            if valid:
                for index, token, entity_id in additions:
                    self.lexicon.setdefault(index, {})[token] = entity_id
                return True
        return False

    def _generalize(self, first: Interaction, second: Interaction) -> Construction | None:
        first_tokens = first.tokens()
        second_tokens = second.tokens()
        if len(first_tokens) != len(second_tokens):
            return None
        if first_tokens[first.change_word_index] != second_tokens[second.change_word_index]:
            return None
        if first.change_word_index != second.change_word_index:
            return None

        first_referents = first.referent_map()
        second_referents = second.referent_map()
        if first_referents.keys() != second_referents.keys():
            return None
        if first.change_word_index in first_referents:
            return None

        first_changed = first.before.changed_entities(first.after)
        second_changed = second.before.changed_entities(second.after)
        if len(first_changed) != 1 or len(second_changed) != 1:
            return None

        first_changed_id = next(iter(first_changed))
        second_changed_id = next(iter(second_changed))
        first_changed_positions = [i for i, entity in first_referents.items() if entity == first_changed_id]
        second_changed_positions = [i for i, entity in second_referents.items() if entity == second_changed_id]
        if len(first_changed_positions) != 1 or first_changed_positions != second_changed_positions:
            return None

        grounded_positions = tuple(sorted(first_referents))
        if not grounded_positions:
            return None
        pattern: list[str | None] = []
        for index, (first_token, second_token) in enumerate(zip(first_tokens, second_tokens)):
            if index in first_referents:
                if first_token == second_token:
                    return None
                pattern.append(None)
            else:
                if first_token != second_token:
                    return None
                pattern.append(first_token)

        first_properties = self._changed_properties(first.before, first.after, first_changed_id)
        second_properties = self._changed_properties(second.before, second.after, second_changed_id)
        if first_properties != second_properties or not first_properties:
            return None

        return Construction(
            first_tokens[first.change_word_index],
            tuple(pattern),
            grounded_positions,
            grounded_positions.index(first_changed_positions[0]),
            first_properties,
        )

    @staticmethod
    def _changed_properties(before: Scene, after: Scene, entity_id: str) -> tuple[str, ...]:
        before_properties = dict(before.entity_map()[entity_id].properties)
        after_properties = dict(after.entity_map()[entity_id].properties)
        return tuple(sorted(
            key for key in before_properties.keys() | after_properties.keys()
            if before_properties.get(key) != after_properties.get(key)
        ))

    def _add_lexicon(self, interaction: Interaction, construction: Construction) -> None:
        tokens = interaction.tokens()
        for index in construction.participant_positions:
            entity_id = interaction.referent_map()[index]
            self.lexicon.setdefault(index, {})[tokens[index]] = entity_id
