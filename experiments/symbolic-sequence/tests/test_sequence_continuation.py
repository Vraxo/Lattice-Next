import unittest

from symbolic_sequence import (
    END_OF_SEQUENCE,
    SequenceContinuationModel,
    Token,
    TokenStream,
    tokenize,
)


class SequenceContinuationTests(unittest.TestCase):
    def test_one_model_continues_plain_text_and_turn_marked_dialogue(self):
        model = SequenceContinuationModel(maximum_context=4)

        model.observe(tokenize("The old house stood at the edge of the forest"))
        model.observe(tokenize("The old house stood at the edge of the meadow"))

        text_result = model.continue_from(
            tokenize("The old house stood at the edge of"),
            stop_tokens=(END_OF_SEQUENCE,),
        )

        self.assertEqual(
            ("the", "forest", END_OF_SEQUENCE),
            tuple(token.value for token in text_result.tokens),
        )
        self.assertTrue(text_result.stopped)

        conversation = TokenStream()
        conversation.append_turn("user", "Hi")
        conversation.append_turn("assistant", "Hello there.")
        model.observe(conversation)

        dialogue_prefix = (
            Token("<user>"),
            *tokenize("Hi"),
            Token("</turn>"),
            Token("<assistant>"),
        )
        dialogue_result = model.continue_from(
            dialogue_prefix,
            stop_tokens=("</turn>",),
        )

        self.assertEqual(
            ("Hello", "there.", "</turn>"),
            tuple(token.value for token in dialogue_result.tokens),
        )
        self.assertTrue(dialogue_result.stopped)

    def test_previous_turns_are_available_as_one_continuation_context(self):
        model = SequenceContinuationModel(maximum_context=32)
        conversation = TokenStream()
        conversation.append_turn("user", "My name is Mira")
        conversation.append_turn("assistant", "I will remember that")
        conversation.append_turn("user", "What is my name")

        prefix = (
            *tuple(conversation),
            Token("<assistant>"),
        )
        conversation.append_turn("assistant", "Your name is Mira")
        model.observe(conversation)

        prediction = model.predict_next(prefix)

        self.assertIsNotNone(prediction)
        self.assertEqual("Your", prediction.token.value)
        self.assertEqual(len(prefix), prediction.context_length)

    def test_unknown_context_does_not_fall_back_to_an_unconditional_guess(self):
        model = SequenceContinuationModel()
        model.observe(tokenize("The cat sat on the mat"))

        self.assertIsNone(model.predict_next(tokenize("A sentence never seen")))

        result = model.continue_from(tokenize("A sentence never seen"))
        self.assertTrue(result.exhausted)
        self.assertEqual((), result.tokens)

    def test_observations_do_not_create_transitions_between_sequences(self):
        model = SequenceContinuationModel(maximum_context=2)
        model.observe(tokenize("red fox"))
        model.observe(tokenize("blue bird"))

        prediction = model.predict_next((Token("fox"),))
        self.assertEqual(END_OF_SEQUENCE, prediction.token.value)

        self.assertIsNone(model.predict_next((Token("fox"), Token("blue"))))

    def test_invalid_context_limit_and_empty_observation_are_rejected(self):
        with self.assertRaises(ValueError):
            SequenceContinuationModel(maximum_context=-1)

        model = SequenceContinuationModel()
        with self.assertRaises(ValueError):
            model.observe(())


if __name__ == "__main__":
    unittest.main()
