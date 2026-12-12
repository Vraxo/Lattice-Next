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

    def test_plain_message_is_not_misrepresented_as_a_reply(self):
        output, _ = self.run_script(["hi", ":quit"])

        self.assertIn("Lattice › I don't know how to reply to that yet.", output)
        self.assertIn("Lattice › I've retained the turn, but I haven't interpreted its meaning.", output)
        self.assertNotIn("Lattice › I've retained that turn in the conversation context.", output)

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

        self.assertTrue(any("Does any word or phrase" in line for line in output))
        self.assertTrue(any("Which word or phrase" in line for line in output))
        self.assertIn("Lattice › Resolved reading: Mira waved.", output)
        self.assertIn("she → Mira", output)
        self.assertEqual(prompts[0], "you › ")
        self.assertEqual(prompts[1], "you › ")
        self.assertEqual(prompts[2], "clarify › ")

    def test_commands_work_while_a_clarification_is_pending(self):
        output, prompts = self.run_script([
            "Mira arrived.",
            "She waved.",
            ":status",
            ":references",
            ":stream",
            "no",
            ":quit",
        ])

        self.assertIn("Turns retained: 1", output)
        self.assertIn("Awaiting clarification: reference-check", output)
        self.assertIn("No reference mappings have been learned.", output)
        self.assertTrue(any("<user>" in line and "<assistant>" in line for line in output))
        self.assertEqual(prompts[2], "clarify › ")

    def test_history_and_reset_are_available(self):
        output, _ = self.run_script([
            "Mira arrived.",
            ":history",
            ":reset",
            ":status",
            ":history",
            ":quit",
        ])

        self.assertIn(" 1. Mira arrived.", output)
        self.assertIn("Conversation reset. Learned references and history were cleared.", output)
        self.assertIn("Turns retained: 0", output)
        self.assertIn("No completed user turns.", output)

    def test_unknown_commands_are_reported(self):
        output, _ = self.run_script([":unknown", ":quit"])
        self.assertIn("Unknown command: :unknown. Enter :help for available commands.", output)

    def test_eof_exits_cleanly(self):
        output = []

        def end_input(_):
            raise EOFError

        run_chat(end_input, output.append)
        self.assertEqual(output[-1], "Conversation ended.")


if __name__ == "__main__":
    unittest.main()
