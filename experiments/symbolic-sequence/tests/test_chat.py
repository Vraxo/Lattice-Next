import unittest

from chat import run_chat


class InteractiveChatTests(unittest.TestCase):
    def run_script(self, lines):
        remaining = iter(lines)
        output = []
        prompts = []

        def input_line(prompt):
            prompts.append(prompt)
            return next(remaining)

        def output_line(line):
            output.append(line)

        run_chat(input_line, output_line)
        return output, prompts

    def test_runs_a_live_turn_and_teaches_a_reference(self):
        output, prompts = self.run_script([
            "Mira arrived.",
            "She waved.",
            "yes",
            "She",
            "Mira",
            "yes",
            "no",
            ":references",
            ":quit",
        ])

        self.assertIn("Lattice › I've retained that turn in the conversation context.", output)
        self.assertTrue(any("Does any word or phrase" in line for line in output))
        self.assertTrue(any("Which word or phrase" in line for line in output))
        self.assertIn("Lattice › Resolved reading: Mira waved.", output)
        self.assertIn("she → Mira", output)
        self.assertEqual(prompts[0], "you › ")
        self.assertEqual(prompts[1], "you › ")
        self.assertEqual(prompts[2], "clarification › ")

    def test_commands_work_while_a_clarification_is_pending(self):
        output, _ = self.run_script([
            "Mira arrived.",
            "She waved.",
            ":references",
            ":stream",
            "no",
            ":quit",
        ])

        self.assertIn("No reference mappings have been learned.", output)
        self.assertTrue(any("<user>" in line and "<assistant>" in line for line in output))
        self.assertIn("Lattice › I've retained that turn in the conversation context.", output)

    def test_eof_exits_cleanly(self):
        output = []

        def end_input(_):
            raise EOFError

        run_chat(end_input, output.append)
        self.assertEqual(output[-1], "Conversation ended.")


if __name__ == "__main__":
    unittest.main()
