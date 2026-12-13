"""Show the shared continuation path for plain text and dialogue."""

from symbolic_sequence import (
    END_OF_SEQUENCE,
    END_OF_TURN,
    SequenceContinuationModel,
    Token,
    TokenStream,
    tokenize,
)


def main() -> None:
    model = SequenceContinuationModel(maximum_context=4)

    model.observe(tokenize("The old house stood at the edge of the forest"))
    model.observe(tokenize("The old house stood at the edge of the meadow"))

    text_prefix = tokenize("The old house stood at the edge of")
    text_result = model.continue_from(
        text_prefix,
        stop_tokens=(END_OF_SEQUENCE,),
    )
    print("Text continuation:", text_result.text)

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
        stop_tokens=(END_OF_TURN,),
    )
    print("Dialogue continuation:", dialogue_result.text)


if __name__ == "__main__":
    main()
