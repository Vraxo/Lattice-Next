import unittest

from learner import ConstructionLearner, Meaning, Observation


class ConstructionLearnerTests(unittest.TestCase):
    def setUp(self) -> None:
        self.learner = ConstructionLearner()
        first = Observation.create(
            "Mira pushes the box.",
            Meaning.create("push", agent="person:mira", patient="object:box"),
            **{"0": "person:mira", "3": "object:box"},
        )
        second = Observation.create(
            "Theo pushes the crate.",
            Meaning.create("push", agent="person:theo", patient="object:crate"),
            **{"0": "person:theo", "3": "object:crate"},
        )
        self.assertFalse(self.learner.learn(first))
        self.assertTrue(self.learner.learn(second))

    def test_learns_a_reusable_form_meaning_construction(self) -> None:
        self.assertEqual(len(self.learner.constructions), 1)
        self.assertEqual(len(self.learner.pending), 0)
        self.assertEqual(
            self.learner.constructions[0].describe(),
            "<agent> pushes the <patient> .",
        )

    def test_comprehends_unseen_combinations(self) -> None:
        self.assertEqual(
            self.learner.comprehend("Mira pushes the crate."),
            Meaning.create("push", agent="person:mira", patient="object:crate"),
        )
        self.assertEqual(
            self.learner.comprehend("Theo pushes the box."),
            Meaning.create("push", agent="person:theo", patient="object:box"),
        )

    def test_produces_language_from_a_novel_meaning_combination(self) -> None:
        meaning = Meaning.create("push", agent="person:theo", patient="object:box")
        self.assertEqual(self.learner.produce(meaning), "Theo pushes the box.")

    def test_does_not_accept_reversed_roles(self) -> None:
        self.assertIsNone(self.learner.comprehend("The box pushes Mira."))

    def test_different_predicates_do_not_generalize(self) -> None:
        learner = ConstructionLearner()
        first = Observation.create(
            "Mira pushes the box.",
            Meaning.create("push", agent="person:mira", patient="object:box"),
            **{"0": "person:mira", "3": "object:box"},
        )
        second = Observation.create(
            "Theo pulls the crate.",
            Meaning.create("pull", agent="person:theo", patient="object:crate"),
            **{"0": "person:theo", "3": "object:crate"},
        )
        learner.learn(first)
        self.assertFalse(learner.learn(second))
        self.assertEqual(len(learner.constructions), 0)

    def test_new_grounded_words_can_fill_an_existing_slot(self) -> None:
        observation = Observation.create(
            "Nora pushes the ball.",
            Meaning.create("push", agent="person:nora", patient="object:ball"),
            **{"0": "person:nora", "3": "object:ball"},
        )
        self.assertFalse(self.learner.learn(observation))
        self.assertEqual(
            self.learner.comprehend("Nora pushes the ball."),
            observation.meaning,
        )


if __name__ == "__main__":
    unittest.main()
