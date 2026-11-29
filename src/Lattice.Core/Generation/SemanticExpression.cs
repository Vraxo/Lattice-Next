using System.Collections.Immutable;

namespace Lattice.Core.Generation;

public enum SemanticExpressionOperator
{
    Add,
    Subtract,
    Multiply,
    Divide,
    Remainder,
    Equal,
    NotEqual,
    LessThan,
    LessThanOrEqual,
    GreaterThan,
    GreaterThanOrEqual,
    And,
    Or,
    Not,
    Positive,
    Negative
}

/// <summary>A language-neutral expression node. Syntax is supplied by a selected language pack.</summary>
public abstract record SemanticExpression;

public sealed record SemanticNameExpression(string Name) : SemanticExpression;

/// <summary>A non-negative invariant decimal number, using ASCII digits and an optional dot.</summary>
public sealed record SemanticNumberExpression(string Value) : SemanticExpression;

public sealed record SemanticTextExpression(string Value) : SemanticExpression;

public sealed record SemanticBooleanExpression(bool Value) : SemanticExpression;

public sealed record SemanticUnaryExpression(
    SemanticExpressionOperator Operator,
    SemanticExpression Operand) : SemanticExpression;

public sealed record SemanticBinaryExpression(
    SemanticExpressionOperator Operator,
    SemanticExpression Left,
    SemanticExpression Right) : SemanticExpression;

public sealed record SemanticFunctionCallExpression(
    string Name,
    ImmutableArray<SemanticExpression> Arguments) : SemanticExpression;

/// <summary>
/// An access to one member of one value: the value that owns it and the member it exposes. The target is
/// any expression, so a member can be reached through a name, a call, or another member. The selected
/// language pack spells the separator.
/// </summary>
public sealed record SemanticMemberAccessExpression(
    SemanticExpression Target,
    string Member) : SemanticExpression;

/// <summary>
/// The argument the running program receives at one position, for example the directory a program was
/// started with. The selected language pack spells how a program reads its arguments.
/// </summary>
public sealed record SemanticProgramArgumentExpression(int Position) : SemanticExpression;

/// <summary>
/// Calls one method on a value the program already holds, for example asking a text value for its
/// trimmed form. The selected language pack spells how a member is reached and how a call is written,
/// so no requirement names a language construct.
/// </summary>
public sealed record SemanticMethodCallExpression(
    SemanticExpression Target,
    string Method,
    ImmutableArray<SemanticExpression> Arguments) : SemanticExpression;

/// <summary>
/// Converts one value to a target value kind, for example reading text as a number. The selected
/// language pack spells the conversion for each target kind, so no requirement names a language construct.
/// </summary>
public sealed record SemanticConversionExpression(
    SemanticValueKind Target,
    SemanticExpression Value) : SemanticExpression;

/// <summary>
/// One text value assembled from literal fragments and embedded values, for example a greeting around a
/// name. The selected language pack spells how a text value is built from its parts.
/// </summary>
public sealed record SemanticTextTemplateExpression(
    ImmutableArray<SemanticExpression> Parts) : SemanticExpression;

/// <summary>One field of a record literal: the field name and the value it holds.</summary>
public sealed record SemanticRecordEntry(string Name, SemanticExpression Value);

/// <summary>
/// A literal list of values, used for request-declared data a program holds, such as a list of records it
/// writes out. The selected language pack spells the brackets and the separators.
/// </summary>
public sealed record SemanticListLiteralExpression(
    ImmutableArray<SemanticExpression> Items) : SemanticExpression;

/// <summary>
/// A literal record of named fields, used for request-declared data a program holds. The selected language
/// pack spells the braces, the separators, and how one field name is written.
/// </summary>
public sealed record SemanticRecordLiteralExpression(
    ImmutableArray<SemanticRecordEntry> Entries) : SemanticExpression;

/// <summary>
/// A literal mapping from keys to values, used for request-declared dictionaries. Keys are request text and
/// stay strings; the selected language pack spells the braces, the separators, and how a key is quoted.
/// </summary>
public sealed record SemanticMapLiteralExpression(
    ImmutableArray<SemanticRecordEntry> Entries) : SemanticExpression;

/// <summary>
/// Several values reported side by side, in order, for a request that asks to print more than one thing at
/// once. The values are ordinary expressions; the separator between them is punctuation every target
/// language shares, so no pack field is needed.
/// </summary>
public sealed record SemanticArgumentsExpression(
    ImmutableArray<SemanticExpression> Values) : SemanticExpression;

/// <summary>
/// One value for every item of a collection, written without building an intermediate list. The selected
/// language pack spells the clause, so no requirement names a generator or a comprehension.
/// </summary>
public sealed record SemanticGeneratorExpression(
    string ItemName,
    SemanticExpression Source,
    SemanticExpression Value) : SemanticExpression;

/// <summary>
/// Several values grouped into one ordered value, so one comparison compares them in order. The selected
/// language pack spells how that grouping is asked for.
/// </summary>
public sealed record SemanticTupleExpression(
    SemanticExpression Value) : SemanticExpression;

/// <summary>
/// The ordered numbers a program counts through: from a start value up to, but not including, an end value.
/// A loop that counts rather than walks a collection's elements iterates one of these. The selected language
/// pack spells it, so nothing here names a language's counting function.
/// </summary>
public sealed record SemanticRangeExpression(
    SemanticExpression Start,
    SemanticExpression End) : SemanticExpression;

/// <summary>
/// One value read from another by key, for example the field a record holds under a request-supplied name.
/// The selected language pack spells how a value is indexed, so no requirement names a subscript.
/// </summary>
public sealed record SemanticSubscriptExpression(
    SemanticExpression Target,
    SemanticExpression Key) : SemanticExpression;

/// <summary>
/// A text value in its case-insensitive form, so two spellings of the same word compare equal. The selected
/// language pack spells how that form is asked for, so no requirement names a library method.
/// </summary>
public sealed record SemanticCaseFoldExpression(
    SemanticExpression Value) : SemanticExpression;

/// <summary>
/// The values of a collection in order, keyed by one expression over each item. The selected language pack
/// spells the ordering call, the keyed access, and the descending form, so no requirement names a library
/// function or a lambda.
/// </summary>
public sealed record SemanticSortExpression(
    SemanticExpression Source,
    string ItemName,
    SemanticExpression Key,
    bool Descending) : SemanticExpression;

/// <summary>
/// The number of items a value holds: the characters in a text, the entries in a collection. The selected
/// language pack spells how that count is asked for, so no requirement names a library function.
/// </summary>
public sealed record SemanticLengthExpression(
    SemanticExpression Value) : SemanticExpression;

/// <summary>
/// The total of the values a collection holds. The selected language pack spells how that total is taken,
/// so no requirement names a library function.
/// </summary>
public sealed record SemanticTotalExpression(
    SemanticExpression Source) : SemanticExpression;

/// <summary>
/// A mapping a program will fill in later, carrying the note its reader sees. The note is program data; the
/// selected language pack spells how a note is attached to the value it annotates.
/// </summary>
public sealed record SemanticPlaceholderMappingExpression(
    string Note) : SemanticExpression;

/// <summary>
/// The value a knowledge-declared API contract names, such as the datablocks an application exposes. The
/// contract is the knowledge's own id for that part of the API; the selected language pack decides how the
/// contract is spelled, so the same requirement is realizable in any language that declares it and
/// unrealizable — rather than invented — in one that does not.
/// </summary>
public sealed record SemanticApiExpression(string Contract) : SemanticExpression
{
    /// <summary>Ordered input values, including a receiver when the contract declares one.</summary>
    public ImmutableArray<SemanticExpression> Arguments { get; init; } = [];
}

/// <summary>
/// A collection of the source's items that satisfy a predicate, written where it is used rather than bound to
/// a name first. The predicate is an ordinary semantic expression over the item name, and the selected
/// language pack spells the comprehension.
/// </summary>
public sealed record SemanticFilterExpression(
    string ItemName,
    SemanticExpression Source,
    SemanticExpression Predicate) : SemanticExpression;
