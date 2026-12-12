import unittest
from symbolic_sequence import InferenceEngine, TokenStream

class InferenceEngineTests(unittest.TestCase):
    def setUp(self): self.engine = InferenceEngine()

    def test_unifies_query_variables_with_facts(self):
        self.engine.add_fact("owns(Mira, bicycle)")
        self.engine.add_fact("owns(Mira, scooter)")
        self.assertEqual(self.engine.query("owns(Mira, ?thing)"), ({"?thing":"bicycle"},{"?thing":"scooter"}))

    def test_rule_derives_new_relation(self):
        self.engine.add_fact("parent(Mira, Leo)")
        self.engine.add_fact("parent(Leo, Ada)")
        self.engine.add_rule("grandparent(?x, ?z) <- parent(?x, ?y), parent(?y, ?z)")
        self.assertEqual(self.engine.query("grandparent(Mira, ?grandchild)"), ({"?grandchild":"Ada"},))

    def test_same_rule_generalizes_to_other_entities(self):
        for fact in ("parent(Mira, Leo)","parent(Leo, Ada)","parent(Nia, Omar)","parent(Omar, Ivo)"): self.engine.add_fact(fact)
        self.engine.add_rule("grandparent(?x, ?z) <- parent(?x, ?y), parent(?y, ?z)")
        self.assertEqual(self.engine.query("grandparent(Mira, ?who)"), ({"?who":"Ada"},))
        self.assertEqual(self.engine.query("grandparent(Nia, ?who)"), ({"?who":"Ivo"},))

    def test_rule_variables_are_standardized_apart(self):
        for fact in ("edge(A, B)","edge(B, C)","edge(X, Y)"): self.engine.add_fact(fact)
        self.engine.add_rule("path(?a, ?b) <- edge(?a, ?b)")
        self.assertEqual(self.engine.query("path(?from, ?to)"), ({"?from":"A","?to":"B"},{"?from":"B","?to":"C"},{"?from":"X","?to":"Y"}))

    def test_multiple_rules_contribute_answers(self):
        self.engine.add_fact("parent(Mira, Leo)")
        self.engine.add_fact("guardian(Mira, Ada)")
        self.engine.add_rule("related(?x, ?y) <- parent(?x, ?y)")
        self.engine.add_rule("related(?x, ?y) <- guardian(?x, ?y)")
        self.assertEqual(self.engine.query("related(Mira, ?who)"), ({"?who":"Leo"},{"?who":"Ada"}))

    def test_retraction_changes_future_inference(self):
        self.engine.add_fact("parent(Mira, Leo)")
        self.engine.add_fact("parent(Leo, Ada)")
        self.engine.add_rule("grandparent(?x, ?z) <- parent(?x, ?y), parent(?y, ?z)")
        self.assertEqual(len(self.engine.query("grandparent(Mira, ?who)")), 1)
        self.engine.retract_fact("parent(Leo, Ada)")
        self.assertEqual(self.engine.query("grandparent(Mira, ?who)"), ())

    def test_unknown_query_has_no_answers(self):
        self.engine.add_fact("owns(Mira, bicycle)")
        self.assertEqual(self.engine.query("owns(Leo, ?thing)"), ())

    def test_duplicate_facts_and_rules_are_ignored(self):
        self.assertTrue(self.engine.add_fact("parent(Mira, Leo)"))
        self.assertFalse(self.engine.add_fact("parent(Mira, Leo)"))
        rule="ancestor(?x, ?y) <- parent(?x, ?y)"
        self.assertTrue(self.engine.add_rule(rule))
        self.assertFalse(self.engine.add_rule(rule))

    def test_rejects_unbound_head_variables(self):
        with self.assertRaises(ValueError): self.engine.add_rule("orphan(?x) <- parent(Mira, Leo)")

    def test_rejects_variables_in_stored_facts(self):
        with self.assertRaises(ValueError): self.engine.add_fact("parent(?x, Leo)")

    def test_recursive_rules_terminate_on_cycles(self):
        self.engine.add_fact("edge(A, B)")
        self.engine.add_fact("edge(B, A)")
        self.engine.add_rule("reach(?x, ?y) <- edge(?x, ?y)")
        self.engine.add_rule("reach(?x, ?z) <- edge(?x, ?y), reach(?y, ?z)")
        self.assertEqual(self.engine.query("reach(A, ?where)"), ({"?where":"B"},{"?where":"A"}))

    def test_shared_token_stream(self):
        stream=TokenStream()
        engine=InferenceEngine(stream)
        engine.append_user_turn("+ parent(Mira, Leo)")
        engine.append_assistant_turn("Fact added.")
        self.assertEqual(stream.values(), ("<user>","+","parent","(","Mira",",","Leo",")","</turn>","<assistant>","Fact","added",".","</turn>"))

if __name__ == "__main__": unittest.main()
