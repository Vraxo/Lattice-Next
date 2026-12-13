import unittest

from chat import run_chat


class InteractiveChatTests(unittest.TestCase):
    def run_script(self, lines, *, color=False):
        remaining = iter(lines)
        output = []
        prompts = []

        def read(prompt):
            prompts.append(prompt)
            return next(remaining)

        run_chat(read, output.append, color=color)
        return output, prompts

    def test_general_rule_can_be_taught_and_reused(self):
        output, _ = self.run_script([
            "+ parent(Mira, Leo)",
            "+ parent(Leo, Ada)",
            ":rule grandparent(?x, ?z) <- parent(?x, ?y), parent(?y, ?z)",
            "? grandparent(Mira, ?who)",
            "? grandparent(Leo, ?who)",
            ":quit",
        ])
        self.assertIn("Rule added.", output)
        self.assertIn("?who = Ada", output)
        self.assertIn("I don't know.", output)

    def test_multiple_solutions_are_reported(self):
        output, _ = self.run_script([
            "+ owns(Mira, bicycle)",
            "+ owns(Mira, scooter)",
            "? owns(Mira, ?thing)",
            ":quit",
        ])
        self.assertIn("?thing = bicycle; ?thing = scooter", output)

    def test_facts_rules_and_stream_are_inspectable(self):
        output, _ = self.run_script([
            "+ parent(Mira, Leo)",
            ":rule child(?x, ?y) <- parent(?y, ?x)",
            ":facts",
            ":rules",
            ":status",
            ":stream",
            ":quit",
        ])
        self.assertIn("parent(Mira, Leo)", output)
        self.assertIn("child(?x, ?y) <- parent(?y, ?x)", output)
        self.assertIn("Facts: 1", output)
        self.assertIn("Rules: 1", output)
        self.assertIn("Language knowledge: static", output)
        self.assertTrue(any("<user>" in line and "<assistant>" in line for line in output))

    def test_retraction_updates_queries(self):
        output, _ = self.run_script([
            "+ owns(Mira, bicycle)",
            "- owns(Mira, bicycle)",
            "? owns(Mira, ?thing)",
            ":quit",
        ])
        self.assertIn("Fact retracted.", output)
        self.assertIn("I don't know.", output)

    def test_plain_text_prefix_uses_static_symbolic_continuation(self):
        output, _ = self.run_script(["the cat sat on the", ":quit"])

        self.assertIn("mat.", output)
        self.assertNotIn(
            "I retained the turn, but cannot interpret it as a general reply.",
            output,
        )

    def test_plain_text_generation_renders_a_natural_supported_continuation(self):
        output, _ = self.run_script(["the cat sat", ":quit"])

        self.assertIn("on the mat.", output)

    def test_plain_text_generation_shows_candidates_after_a_shared_prefix(self):
        output, _ = self.run_script(["the dog sat", ":quit"])

        response = "\n".join(output)
        self.assertIn("Possible continuations:", response)
        self.assertIn("- on the rug.", response)
        self.assertIn("- on a rug.", response)
        self.assertIn("- on the ottoman.", response)
        self.assertIn("- on an ottoman.", response)
        self.assertNotIn("ambiguous", response)
        self.assertNotIn("underdetermined", response)

    def test_ambiguous_plain_text_prefix_shows_complete_sentences(self):
        output, _ = self.run_script(["the cat", ":quit"])

        response = "\n".join(output)
        self.assertIn("Possible continuations:", response)
        self.assertIn("- sat on the mat.", response)
        self.assertIn("- sits on the mat.", response)
        self.assertIn("- chased the mouse.", response)
        self.assertIn("- chases the mouse.", response)

    def test_ambiguous_and_unsupported_prefixes_do_not_emit_debug_status(self):
        output, _ = self.run_script(["the cat", "hi", ":quit"])

        self.assertFalse(any("ambiguous" in line for line in output))
        self.assertFalse(any("underdetermined" in line for line in output))

    def test_reset_clears_reasoning_state(self):
        output, _ = self.run_script(["+ owns(Mira, bike)", ":reset", ":status", ":quit"])

        self.assertIn("Facts and rules cleared.", output)
        self.assertIn("Facts: 0", output)
        self.assertIn("Rules: 0", output)

    def test_dividers_surround_each_user_message_not_each_response(self):
        output, _ = self.run_script([
            "+ owns(Mira, bicycle)",
            "? owns(Mira, ?thing)",
            ":quit",
        ])

        self.assertEqual(6, output.count("────────────────────────"))
        self.assertLess(
            output.index("────────────────────────"),
            output.index("Fact added."),
        )
        self.assertLess(
            output.index("Fact added."),
            output.index("────────────────────────", output.index("Fact added.")),
        )

    def test_color_is_disabled_by_default(self):
        output, prompts = self.run_script(["+ owns(Mira, bicycle)", ":quit"])

        self.assertTrue(all("\033[" not in line for line in output))
        self.assertTrue(all("\033[" not in prompt for prompt in prompts))

    def test_color_styles_prompt_and_model_output_when_enabled(self):
        output, prompts = self.run_script(
            ["+ owns(Mira, bicycle)", ":quit"],
            color=True,
        )

        self.assertTrue(all(prompt == "\033[1;36m> \033[0m" for prompt in prompts))
        self.assertTrue(any("\033[1;32mFact added.\033[0m" in line for line in output))
        self.assertTrue(any("\033[1;36m" in line for line in output))
        self.assertTrue(any("\033[2m────────────────────────\033[0m" in line for line in output))

    def test_help_has_visual_section_spacing(self):
        output, _ = self.run_script([":help", ":quit"])

        self.assertIn("", output)
        help_title = output.index("REPL commands")
        self.assertEqual("", output[help_title + 1])


    def test_grounded_yes_no_question_gets_a_fact_supported_answer(self):
        output, _ = self.run_script(["Did the cat sit on the mat?", ":quit"])

        self.assertIn("Yes.", output)

    def test_unknown_yes_no_question_does_not_receive_a_guessed_answer(self):
        output, _ = self.run_script(["Did the cat sit on the rug?", ":quit"])

        self.assertIn("I don't know.", output)
        self.assertNotIn("Yes.", output)


    def test_where_question_gets_a_fact_grounded_natural_language_answer(self):
        output, _ = self.run_script(["Where did the cat sit?", ":quit"])

        self.assertIn("The cat sat on the mat.", output)

    def test_ambiguous_wh_question_does_not_choose_a_world_fact(self):
        output, _ = self.run_script(["Where did the dog sit?", ":quit"])

        self.assertIn("There is more than one possible answer.", output)
        self.assertNotIn("The dog sat on the rug.", output)


if __name__ == "__main__":
    unittest.main()
