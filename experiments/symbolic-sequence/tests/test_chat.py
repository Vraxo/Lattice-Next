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
        self.assertIn("Lattice › Rule added.", output)
        self.assertIn("Lattice › ?who = Ada", output)
        self.assertIn("Lattice › I don't know.", output)

    def test_multiple_solutions_are_reported(self):
        output, _ = self.run_script([
            "+ owns(Mira, bicycle)",
            "+ owns(Mira, scooter)",
            "? owns(Mira, ?thing)",
            ":quit",
        ])
        self.assertIn("Lattice › ?thing = bicycle; ?thing = scooter", output)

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
        self.assertTrue(any("<user>" in line and "<assistant>" in line for line in output))

    def test_retraction_updates_queries(self):
        output, _ = self.run_script([
            "+ owns(Mira, bicycle)",
            "- owns(Mira, bicycle)",
            "? owns(Mira, ?thing)",
            ":quit",
        ])
        self.assertIn("Lattice › Fact retracted.", output)
        self.assertIn("Lattice › I don't know.", output)

    def test_ordinary_english_is_not_claimed_as_understood(self):
        output, _ = self.run_script(["hi", ":quit"])
        self.assertTrue(any(
            "Ordinary English is retained" in line for line in output
        ))
        self.assertTrue(any(
            "cannot interpret it as a general reply" in line for line in output
        ))

    def test_reset_clears_reasoning_and_dialogue(self):
        output, _ = self.run_script(["+ owns(Mira, bike)", ":reset", ":status", ":quit"])
        self.assertIn(
            "Facts, rules, references, and conversation history cleared.",
            output,
        )
        self.assertIn("Facts: 0", output)
        self.assertIn("Rules: 0", output)

    def test_turns_are_separated_by_empty_output_lines(self):
        output, _ = self.run_script([
            "+ owns(Mira, bicycle)",
            "? owns(Mira, ?thing)",
            ":quit",
        ])
        first_response = output.index("Lattice › Fact added.")
        second_prompt_separator = output.index("", first_response + 1)
        self.assertEqual("", output[second_prompt_separator])
        self.assertLess(second_prompt_separator, output.index("Lattice › ?thing = bicycle"))

    def test_color_is_disabled_by_default(self):
        output, prompts = self.run_script(["+ owns(Mira, bicycle)", ":quit"])

        self.assertTrue(all("\033[" not in line for line in output))
        self.assertTrue(all("\033[" not in prompt for prompt in prompts))

    def test_color_styles_prompt_and_model_output_when_enabled(self):
        output, prompts = self.run_script(
            ["+ owns(Mira, bicycle)", ":quit"],
            color=True,
        )

        self.assertTrue(any("\033[1;36m" in prompt for prompt in prompts))
        self.assertTrue(any("\033[1;32mLattice ›\033[0m Fact added." in line for line in output))
        self.assertTrue(any("\033[1;36m" in line for line in output))

    def test_help_has_visual_section_spacing(self):
        output, _ = self.run_script([":help", ":quit"])

        self.assertIn("", output)
        help_title = output.index("Symbolic notation (not English parsing)")
        self.assertEqual("", output[help_title + 1])

if __name__ == "__main__":
    unittest.main()
