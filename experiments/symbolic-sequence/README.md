# Symbolic sequence experiment 0.11

An isolated symbolic sequence research prototype with a general first-order inference kernel: open-vocabulary predicates, variables, unification, reusable rules, and query evaluation. The interactive REPL exposes this kernel directly.

This is not a general conversational English system. It uses no neural weights, pretrained models, embeddings, corpus lookup, or production Lattice code.

## Run

From this directory:

```sh
python -m unittest discover -s tests -v
python chat.py
```

## Interactive symbolic inference

Facts are ground predicate expressions:

```text
you › + parent(Mira, Leo)
Lattice › Fact added.
you › + parent(Leo, Ada)
Lattice › Fact added.
```

Rules use variables prefixed with ?:

```text
you › :rule grandparent(?x, ?z) <- parent(?x, ?y), parent(?y, ?z)
Lattice › Rule added.
```

Queries unify a pattern with stored facts and rule conclusions:

```text
you › ? grandparent(Mira, ?who)
Lattice › ?who = Ada
```

The same rule applies to other entities without writing another handler or rule. Multiple solutions are returned. Unknown queries return I don't know.

## General mechanisms implemented

- Predicate expressions with arbitrary predicate names and arities.
- Variables and substitution.
- Unification of terms and predicates.
- Rule variables standardized apart on each application.
- Conjunctive rule bodies.
- Recursive rule application with variant-cycle protection and a depth bound.
- Duplicate fact/rule suppression and explicit fact retraction.
- One shared append-only token stream for symbolic input/output and reference dialogue.

## Boundaries

This is a small Datalog-style fragment, not a complete first-order theorem prover. It has no function terms, negation, disjunction, equality axioms, types, quantifier syntax, proof explanations, or automatic rule induction. Rules are supplied in explicit symbolic notation. It does not infer that ordinary English sentences encode these predicates or rules. The conversational reference learner remains a separate narrow experiment.

The point is a reusable reasoning mechanism, not a hand-coded catalog of domain-specific answers.
