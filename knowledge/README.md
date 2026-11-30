# Foundational semantic world model

The default ontology is authored in forty-one independent modules under `knowledge/domains/`. The runtime composes all modules before validating references and reasoning over the graph.

## One relation graph

Every asserted relationship uses `relationAssertions`. Relation signatures declare the kinds of their arguments:

- `is-a`: **Type → Type**. For example, `fish is-a animal`.
- `instance-of`: **Individual → Type**. For example, `tope instance-of fish`.
- Ordinary domain relations: generally **Individual → Individual**, such as `piano-hammers strikes piano-strings`.

The reasoner uses the same graph for transitive subtype checks, inherited individual membership, structural classification, and relation evidence. There is no separate `parents` hierarchy or `typeAssertions` collection in version 3.

## Type definitions

Each type has an explicit status:

- **Primitive** marks a semantic starting point whose membership is asserted or inherited. A primitive is not defined merely by its place in the taxonomy.
- **Defined** requires a sufficient class expression. Membership is derived only when that expression is satisfied.

Necessary restrictions use positive existential forms: `some(relation, targetType)`. They constrain instances but do not establish membership by themselves. Sufficient expressions support positive existential (`some`) and universal (`all`) relation restrictions, nested fillers, and combinations using `and` and `or`. A universal restriction applies to every asserted filler reached through its relation; pair it with an existential restriction when at least one filler must exist.

The current expression language does not support negation, cardinality, equality/inequality, inverse-role reasoning, or unrestricted first-order logic.

## Module layout

- `core.toon`: shared root concepts and the general `is-a` and `instance-of` relation signatures.
- `instruments.toon`: instrument kinds, mechanisms, components, and examples.
- `charged-particle-physics.toon`: charged-particle concepts and proton mass and charge properties.
- `language-model-sampling.toon`: language-model sampling concepts, parameters, and their relationships.
- `python-language-foundations.toon`: programming-language concepts, types, operations, and structural relationships.
- `geometry.toon`: geometric structures and directions.
- `mechanics.toon`: forces, loads, mechanical states, deformation, and behavior.
- `games.toon`: reusable game, player, field, entity, control, rule, objective, score, and condition concepts.
- `pong.toon`: Pong's semantic entities, relationships, rules, and typed numeric defaults; it contains no source or generation recipe.
- `language.toon`: lexical semantics.
- `economics.toon`: economics, labour markets, and research references.
- `software.toon`: scientific software, capabilities, and application domains.
- `biology.toon`: animal and fish classification.
- `animal-survival.toon`: animal adaptations and survival abilities.
- `un-headquarters.toon`: United Nations headquarters location and acquisition contributions.
- `mobile-phones.toon`: mobile-phone use, adverse effects, and contributing mechanisms.
- `running.toon`: beginner running practices, their purposes, and safety guidance.
- `television.toon`: a television series, its season-four episodes, and director credits.
- `diy-curtain-tiebacks.toon`: DIY project ideas represented through materials, construction techniques, and fastening methods.
- `business-ideas.toon`: business venture ideas represented through customer segments, problems, offerings, and revenue models.
- `conversational-ai-assistants.toon`: conversational AI projects, access models, licensing, benefits, and comparable assistants.
- `golf-companies.toon`: prominent golf equipment companies classified under a shared company type.
- `olympic-records.toon`: Olympic athletes and numeric gold-medal counts for maximum-value reasoning.
- `dutch-artists.toon`: Dutch artists, artworks, and painting relations.
- `sunset-and-day-night.toon`: the causal link between Earth's rotation, sunset, the end of daylight, and the start of night.
- `calculus-and-lhopitals-rule.toon`: L'Hôpital's Rule, its indeterminate forms and conditions, and its connection to broader calculus applications.
- `music-composition-and-theory.toon`: music composition, entry-level methods, helpful theory topics, and advanced study areas.
- `us-mountain-elevations.toon`: mountain elevations and the distinction between the contiguous 48 states and the broader continental U.S. including Alaska.
- `1980s-comedy-films.toon`: notable 1980s comedy films, their release years, and their comedy styles.
- `golf-regional-terms.toon`: golf scoring terminology, alternate names by language variety, and score relative to par.
- `full-english-breakfast.toon`: common and optional ingredients of a full English breakfast.
- `new-jersey-road-trip.toon`: a structured three-day Central New Jersey route, its ordered days, destinations, and activities.
- `manual-transmission-operation.toon`: the controls, ordered operating procedure, and safety guidance for a manual-transmission car.
- `empty-beverage-can-reuse.toon`: beverage-can features, five reusable applications, preparation actions, and handling cautions.
- `family-matters-characters.toon`: Steve Urkel, the Winslow family, Family Matters, and their typed neighbor and character relations.
- `georgia-film-production.toon`: Georgia's film-production incentives, workforce, infrastructure, filming locations, climate, costs, and local support.
- `transportation-classification.toon`: useful and unsuitable objects for transportation.
- `contrastive-learning.toon`: positive and negative training pairs, embeddings, the contrastive objective, an image example, and applications.
- `search-engine-optimization.toon`: an ordered beginner learning path for improving a webpage's search visibility.
- `blender-object-replacement-script.toon`: semantic steps and Blender APIs for replacing named objects with point lights.
- `astrophotography-hobby.toon`: beginner astrophotography activities, their goals, equipment, skill levels, and a core optical-safety warning.

Concept IDs are globally unique. Cross-module references are resolved after composition. Version 3 requires explicit primitive/defined declarations and uses only the common relation graph for asserted facts. Version 1 and 2 documents remain readable: the loader translates their `parents` and `typeAssertions` into `is-a` and `instance-of` relations respectively.

## Authoring modules

The semantic-domain modules, language packs, and sequence knowledge are authored in TOON v4.4. The `.toon` files are canonical; do not add parallel JSON copies.

- Use tabular arrays for uniform objects whose fields are all scalar values.
- Use nested list/object form when array items contain nested arrays or objects.
- Keep semantic values unchanged when editing or converting a module. Validate documents with the strict decoder and the relevant knowledge loader.
- JSON remains supported at runtime for external or not-yet-migrated inputs, but checked-in knowledge modules use TOON.

## Representation rules

Foundational knowledge stores semantic structure, not evidence packaging or presentation prose:

- No `parents`, `typeAssertions`, `sourceText`, or `sourceUrl` fields in version 3 modules.
- No quotation or citation metadata attached to concepts, definitions, or assertions.
- No URI-valued data properties in the foundational ontology.
- Relation identifiers, argument kinds, typed concepts, class expressions, and graph assertions carry the meaning.

External evidence and retrieval metadata belong in a separate evidence/ingestion layer. They are not prerequisites for loading or reasoning over the ontology. Explanatory sentences are generated from semantic structure; they are not stored as definitions.

## Model size

Declared collection counts across all forty-one modules (as of 2026-11-30):

- 995 concepts
- 349 type declarations (311 primitive, 38 defined)
- 265 relation signatures
- 1774 relation assertions:
  - 356 `is-a`
  - 667 `instance-of`
  - 751 ordinary individual-to-individual relations
- 541 lexical forms
- 33 numeric data properties
- 80 numeric data assertions

## Audit boundary

121 concepts are explicitly primitive and 37 have sufficient definitions. Primitive status marks a deliberately incomplete or foundational point in the ontology; it does not imply that the concept is inherently irreducible. The model does not yet represent force magnitudes, dimensions, material constitutive laws, quantitative compliance, yield limits, or elastic recovery.

Relations with positive `order` values participate in sequential mechanism chains; zero-order relations are not traversed as chain steps. Some zero-order links are structural or attribute relations, while others connect a playing interface to its mechanism and remain outside the current chain traversal.
