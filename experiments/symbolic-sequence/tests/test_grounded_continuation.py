import unittest

from symbolic_sequence import GroundedSequenceContinuation, EntitySlot


class GroundedSequenceContinuationTests(unittest.TestCase):
    def setUp(self):
        self.learner = GroundedSequenceContinuation()

    def acquire_sits_on(self):
        self.assertIsNone(self.learner.observe(
            "The cat sat on the mat.",
            "cat",
            "sits_on",
            "mat",
        ))
        question = self.learner.observe(
            "The dog sat on the rug.",
            "dog",
            "sits_on",
            "rug",
        )
        self.assertIsNotNone(question)
        construction = self.learner.answer(True)
        self.assertEqual("sits_on", construction.relation)
        return construction

    def test_induces_entity_slots_from_whole_grounded_sentences(self):
        construction = self.acquire_sits_on()

        self.assertEqual(
            (
                "the",
                EntitySlot("subject"),
                "sat",
                "on",
                "the",
                EntitySlot("object"),
            ),
            construction.parts,
        )

    def test_continues_the_cat_sentence_from_grounded_knowledge(self):
        self.acquire_sits_on()

        result = self.learner.continue_text("the cat sat on the")

        self.assertEqual("proposed", result.status)
        self.assertEqual("mat", result.next_symbol)
        self.assertEqual(("sits_on(('cat',), ('mat',))",), result.evidence)

    def test_same_construction_generalizes_to_a_new_entity_pair(self):
        self.acquire_sits_on()
        self.learner.add_fact("bird", "sits_on", "branch")

        result = self.learner.continue_text("the bird sat on the")

        self.assertEqual("proposed", result.status)
        self.assertEqual("branch", result.next_symbol)

    def test_distinct_matching_facts_remain_ambiguous(self):
        self.acquire_sits_on()
        self.learner.add_fact("cat", "sits_on", "cushion")

        result = self.learner.continue_text("the cat sat on the")

        self.assertEqual("ambiguous", result.status)
        self.assertCountEqual(("cushion", "mat"), result.alternatives)

    def test_does_not_invent_an_object_for_an_unknown_subject(self):
        self.acquire_sits_on()

        result = self.learner.continue_text("the horse sat on the")

        self.assertEqual("underdetermined", result.status)
        self.assertIsNone(result.next_symbol)

    def test_does_not_continue_without_an_acquired_construction(self):
        result = self.learner.continue_text("the cat sat on the")

        self.assertEqual("underdetermined", result.status)

    def test_rejecting_the_acquired_construction_stores_nothing(self):
        self.learner.observe("The cat sat on the mat.", "cat", "sits_on", "mat")
        question = self.learner.observe("The dog sat on the rug.", "dog", "sits_on", "rug")
        self.assertIsNotNone(question)

        self.assertIsNone(self.learner.answer(False))
        self.assertIsNone(self.learner.construction)
        self.assertEqual((), self.learner.facts)

    def test_different_surface_arrangements_do_not_merge(self):
        self.learner.observe("The cat sat on the mat.", "cat", "sits_on", "mat")
        self.assertIsNone(
            self.learner.observe("A dog rested atop the rug.", "dog", "sits_on", "rug")
        )
        self.assertIsNone(self.learner.construction)

    def test_can_continue_multiword_entity_values_one_token_at_a_time(self):
        self.acquire_sits_on()
        self.learner.add_fact("small bird", "sits_on", "old oak branch")

        first = self.learner.continue_text("the small bird sat on the")
        self.assertEqual(("proposed", "old"), (first.status, first.next_symbol))

        second = self.learner.continue_text("the small bird sat on the old")
        self.assertEqual(("proposed", "oak"), (second.status, second.next_symbol))

        third = self.learner.continue_text("the small bird sat on the old oak")
        self.assertEqual(("proposed", "branch"), (third.status, third.next_symbol))

    def test_new_matching_grounded_sentence_adds_another_fact(self):
        self.acquire_sits_on()
        self.assertIsNone(self.learner.observe(
            "The bird sat on the branch.",
            "bird",
            "sits_on",
            "branch",
        ))

        result = self.learner.continue_text("the bird sat on the")

        self.assertEqual(("proposed", "branch"), (result.status, result.next_symbol))

    def test_complete_known_sentence_is_reported_as_complete(self):
        self.acquire_sits_on()

        result = self.learner.continue_text("the cat sat on the mat")

        self.assertEqual("complete", result.status)
        self.assertIsNone(result.next_symbol)

    def test_requires_grounded_entity_phrases_to_occur_once(self):
        with self.assertRaises(ValueError):
            self.learner.observe(
                "The cat watched the cat.",
                "cat",
                "watches",
                "cat",
            )


if __name__ == "__main__":
    unittest.main()
