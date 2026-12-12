import unittest

from interaction import (
    EntityState,
    Interaction,
    InteractiveSymbolicLearner,
    Scene,
)


def scene(mira_x: str, box_x: str, theo_x: str = "0", crate_x: str = "0") -> Scene:
    return Scene.create(
        EntityState.create("mira", x=mira_x),
        EntityState.create("box", x=box_x),
        EntityState.create("theo", x=theo_x),
        EntityState.create("crate", x=crate_x),
    )


class InteractiveSymbolicLearnerTests(unittest.TestCase):
    def setUp(self) -> None:
        self.learner = InteractiveSymbolicLearner()
        first = Interaction.create(
            "Mira daxes the box.",
            scene("0", "0"),
            scene("0", "1"),
            1,
            **{"0": "mira", "3": "box"},
        )
        second = Interaction.create(
            "Theo daxes the crate.",
            scene("0", "0", "0", "0"),
            scene("0", "0", "0", "1"),
            1,
            **{"0": "theo", "3": "crate"},
        )
        self.assertFalse(self.learner.observe(first))
        self.assertTrue(self.learner.observe(second))

    def test_induces_a_construction_without_semantic_role_labels(self) -> None:
        self.assertEqual(len(self.learner.constructions), 1)
        construction = self.learner.constructions[0]
        self.assertEqual(construction.change_word, "daxes")
        self.assertEqual(construction.describe(), "<entity:0> daxes the <entity:3> .")
        self.assertEqual(construction.changed_participant, 1)
        self.assertEqual(construction.changed_properties, ("x",))

    def test_interprets_a_novel_combination_against_observed_world_change(self) -> None:
        result = self.learner.interpret(
            "Mira daxes the crate.",
            scene("0", "0", "0", "0"),
            scene("0", "0", "0", "1"),
        )
        self.assertIsNotNone(result)
        self.assertEqual(result.participants, ("mira", "crate"))
        self.assertEqual(result.changed_participant, 1)

    def test_rejects_an_utterance_whose_predicted_participant_did_not_change(self) -> None:
        result = self.learner.interpret(
            "Mira daxes the crate.",
            scene("0", "0", "0", "0"),
            scene("1", "0", "0", "0"),
        )
        self.assertIsNone(result)

    def test_rejects_multiple_unexplained_changes(self) -> None:
        before = scene("0", "0", "0", "0")
        after = scene("1", "0", "0", "1")
        self.assertIsNone(self.learner.interpret("Mira daxes the crate.", before, after))

    def test_rejects_a_different_kind_of_world_change(self) -> None:
        before = Scene.create(
            EntityState.create("mira", x="0", color="red"),
            EntityState.create("crate", x="0", color="blue"),
        )
        after = Scene.create(
            EntityState.create("mira", x="0", color="red"),
            EntityState.create("crate", x="0", color="green"),
        )
        self.assertIsNone(self.learner.interpret("Mira daxes the crate.", before, after))

    def test_does_not_learn_when_pointed_entity_is_not_the_changed_entity_in_same_slot(self) -> None:
        learner = InteractiveSymbolicLearner()
        first = Interaction.create(
            "Mira daxes the box.", scene("0", "0"), scene("0", "1"), 1,
            **{"0": "mira", "3": "box"},
        )
        second = Interaction.create(
            "Theo daxes the crate.", scene("0", "0", "0", "0"),
            scene("0", "1", "0", "0"), 1,
            **{"0": "theo", "3": "crate"},
        )
        learner.observe(first)
        self.assertFalse(learner.observe(second))
        self.assertEqual(len(learner.constructions), 0)

    def test_new_words_are_grounded_through_pointing_without_changing_construction(self) -> None:
        before = Scene.create(EntityState.create("nora", x="0"), EntityState.create("ball", x="0"))
        after = Scene.create(EntityState.create("nora", x="0"), EntityState.create("ball", x="1"))
        observation = Interaction.create(
            "Nora daxes the ball.", before, after, 1,
            **{"0": "nora", "3": "ball"},
        )
        self.assertFalse(self.learner.observe(observation))
        self.assertEqual(len(self.learner.constructions), 1)
        self.assertIsNotNone(self.learner.interpret("Nora daxes the ball.", before, after))

    def test_rejects_scene_comparison_with_different_entity_sets(self) -> None:
        before = Scene.create(EntityState.create("mira", x="0"))
        after = Scene.create(EntityState.create("box", x="1"))
        with self.assertRaises(ValueError):
            before.changed_entities(after)


if __name__ == "__main__":
    unittest.main()
