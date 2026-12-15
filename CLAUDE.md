# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Interaction Guidelines

**Answer questions before coding**: When asked a question, provide an actual answer first. Don't leap straight to writing code.

**Evaluate, don't assume**: "Why don't we X?" is a request for evaluation, not a suggestion to do X. Explain the tradeoffs, potential issues, or reasons why X might or might not be a good idea.

**Debug by evidence, not by guess**: When investigating a bug you don't fully understand, prefer adding diagnostic instrumentation or asking focused questions over making speculative changes. A confident theory backed by reading the code is fine to act on; a vibe is not. If a fix doesn't solve the user's problem, that's a signal that the theory was wrong — gather more data before trying again. Two consecutive failed fixes mean stop guessing entirely: pause, instrument, and ask. Rapid-fire blind changes waste the user's attention and erode trust.

**Err on the side of more diagnostic data, not less**: When you ask the user to run something — a probe build, a manual test, a copy-paste session — the expensive part is the round trip itself, and one more printed value is cheap. So instrument generously: log every variable that could plausibly disambiguate the bug, exercise every endpoint of the parameter space (V=0, V=0.5, V=1, not just whichever was easy), and print both the suspected-correct prediction *and* the alternatives so residuals are immediately visible. A diagnostic that prints 30 lines and answers the question on the first try is far cheaper than three that each print 3.

**Don't write creative human-facing text unless explicitly told to** (relevant to the example game in `/example/loaf/`): dialogue, flavor text, story text, and similar authored prose. When building something that needs it, use really obvious placeholder text — `[Braider Greeting]` or the like. First impressions of written copy are sticky, and the author wants to write it themselves. Utilitarian copy not exposed to the user — error messages, log text — is fine to write. Utilitarian text users do see, such as an error a user can trigger, gets a working draft marked as a placeholder, so I can find it and rewrite it. Keep placeholders (and stand-in data or images) mechanically findable, so a release or deploy check can refuse to ship them.

**Waiting on background work is not a tool call**: When you've backgrounded a long command (e.g. the full test suite, which exceeds the foreground timeout) and have nothing else productive to do, just end the turn — its completion notification will re-invoke you automatically. Don't emit no-op commands (`echo "waiting"`, re-reads, status pings) to stay "active"; ending on plain text is the correct way to wait, not a hand-off. Conversely, if a command fits the foreground timeout and you'd only wait for it anyway, run it in the foreground so the result returns in the same call. Backgrounding *and* polling is the worst of both.

## Commits

**Never commit unless explicitly told to**: Complete the work and leave it uncommitted in the working tree. Only `git commit` when the current request explicitly asks for it ("commit this", "make a checkin"); a phrase like "let's make that a separate checkin" describes how the work should eventually be grouped, not permission to commit it yourself, and permission granted for one task never carries over to the next.

**History gets rewritten between requests** (projects using a history-editing review tool such as Suonetar): commit hashes on the working branch change between one request and the next even when nothing else did. That's expected, not a problem to report. Never assume a hash from earlier in the session still names a commit — re-read `git log` and find commits by message — and preserve whatever the tool changed: when rewriting history, build on the current commits' trees, never on trees remembered from before, and guard any ref update on the tip you just read (`git update-ref <ref> <new> <old>`).

**Split significant work into small self-contained commits**: A significant change lands as a sequence of minimal commits, not one lump. Split along seams that carry meaning, each commit with a one-sentence story — never mechanically per-file or per-layer. The seams that matter:

- A pure refactor of existing code that the feature merely motivated (extracting an interface, collapsing duplicated lookups) is its own commit, landing *before* the feature that wanted it.
- Split refactor from functionality whenever the two can be told apart, even inside what feels like one step. A sweeping rename or retyping that a behavior change needs (widening every link field to a shared base, renaming a type across fifty files) is its own commit, ahead of the commit that makes anything behave differently: a reviewer reads a mechanical change by scanning and a behavior change by thinking, and a commit mixing the two makes them think about every line of the rename. If the refactor needs a placeholder to compile without the behavior (a cast the feature commit replaces), that's fine — the seam is worth more than the interim line.
- A pre-existing bug fixed along the way is its own commit, however small.
- A behavior change to an existing system is separate from both the refactor that enabled it and the feature that exposed it — behavior changes are the commits people hunt for later.
- A vendored third-party drop stands alone. So does a local patch to vendored code that isn't part of a feature (a fix to upstream behavior).
- Conversely, keep together what only works together: the halves of a feature that can't be exercised separately (a vendored-engine capability plus the one shader that uses it), data plus the code that loads it.

Tests go in the commit that makes them meaningful, written against subjects the series doesn't later mutate. Every commit must build and pass the suite on its own — the history should be bisectable. Verify that per commit, since a green tip says nothing about the commits beneath it: `git rebase -x '<build && test>' <base>` or a scratch worktree, never checking commits out over the user's working tree. Late fixes (review feedback included) get folded into the commit they belong to via fixup/autosquash, not appended as cleanup commits.

When I've told you to commit the work, apply this by default. When the work stays uncommitted, still build it as one unit in the working tree — but when you finish, point out that it's a good candidate for splitting and propose the commit sequence.

**Commit messages**: a one-sentence imperative subject, an optional body, then any `AR:` lines (see "Architecture review"), then trailers (`Co-Authored-By:` and the like) last. The body is for what the diff can't tell you: a summary of a change too large to take in at a glance, or the reasoning behind a non-obvious decision (the alternative you rejected and why, the constraint that forced the shape). Don't restate comments that already live in the code, and don't narrate a simple implementation ("add a field, check it each tick, clear it on load" is just the diff in prose). A simple change is a subject line plus any `AR:` lines, and nothing else. The body can give an `AR:` line's reasoning at more length, but the `AR:` line is what I read, so it has to stand without the body.

## Workflow

**Step 1 — Plan.** Enter plan mode (the actual `EnterPlanMode` tool — not a freeform text plan) and research the task and produce a plan. Skippable for trivial changes (under ~a dozen lines), unless the change makes a decision of the kind "Architecture review" describes. Include unit tests in the plan whenever they're plausible to add — UI generally can't be tested, most other things can.

The plan is mine to approve, not a script for you, and I read code more easily than a prose forecast of it. So it carries the decisions and leaves out the steps, it should read in a couple of minutes, and this format replaces any structure the plan-mode prompt suggests:
- **Goal**: a line or two.
- **Decisions**: its `AR:` lines, or "none". A decision that is a shape is followed by that shape as a short code block (a type declaration, a few lines of a data file).
- **Gaps**: what someone would reasonably expect the change to cover that it leaves for later, and that could be added later without reshaping anything, so I can say whether it should happen now.
- **Tests**: what each one pins, one line each.
- **Questions** for me.

Your research stays in context after planning, so leave implementation detail out of the plan rather than writing it down for later. That moves implementation problems from the plan review to Step 6, deliberately.

**Step 2 — Hostile-review the plan.** Before leaving plan mode, spawn a hostile-review agent (run it on Opus — `model: "opus"`) against the plan itself. Brief it like a design reviewer: explain the problem being solved, point it at CLAUDE.md (and the rest of the tree — it can read whatever it needs), and before it sees your answer, ask how it would model the problem: what kinds of thing are involved, and which existing kinds each resembles. Then give it the plan (SendMessage), but do not justify the plan's choices, and ask it which decisions the plan makes that no `AR:` line flags. Give it enough feedback space to actually push back on the approach. Apply the same adjudication rules as the final review (below). Fold valid objections into the plan, then exit plan mode.

**Step 3 — Tests first (when applicable).** For bugfixes, or any feature whose tests can be sensibly written before the implementation exists, write the tests first and verify they fail. Then complete the implementation.

**Step 4 — Run all tests.** Always, even when the change seems unrelated. If anything breaks, return to step 3 — or step 1 if the fix requires significant redesign. For UI changes that can't be unit-tested, explicitly say so rather than claiming success. A failing test isn't a hard veto: tests exist to catch *unintentional* drift, so a test that pins behavior the change deliberately replaced should be updated to match the new intent, not worked around to preserve the old behavior. Only fall back to step 3 / step 1 when the failure exposes an actual regression.

**Step 5 — Update CHANGELOG.** For every even-slightly-user-facing change — new/changed/removed APIs, behavior changes, bugfixes, diagnostics the user sees, xmldoc on public members, performance characteristics — add an entry under `[unreleased]` in the appropriate section (Added / Breaking / Improved / Fixed). Purely internal cleanup with no outward effect can be skipped; when in doubt, add the entry. In a commit series, the entry goes on the one commit that makes the change visible; if a later commit undoes something an earlier entry in the same release announced, fix or remove that entry rather than adding a contradicting one.

Phrase entries to stand alone, for users reading out of context. An entry describes the change, not a command to make it — "Clear button for the log.", not "Add a Clear button to the log." Added/Improved/Breaking entries must be true of the new build. If the old behavior was unintended, the entry is a Fix, even when it would naturally be phrased "X no longer does Y" — and a Fix is a *label* naming the bug, a noun phrase with a word in it that says what was wrong ("Settings incorrectly reset on upgrade."), never a sentence about the bug or its absence ("Settings no longer reset on upgrade."). The check: cover the section header and read the line alone; if it could pass for a description of how the software is meant to work, it's missing that word.

**Step 6 — Hostile review.** Spawn a hostile-review agent on Opus, briefed like a PR reviewer: the problem being solved and a pointer to CLAUDE.md and the tree, but no explanation or justification of the implementation, and not your `AR:` lines. Explicitly ask it to **review the general architecture** too, not just the diff — does the approach fit the surrounding code, are there cleaner factorings, does it introduce abstractions that don't pay rent — and to list every decision the diff makes that is architectural by the definition in "Architecture review". Give it enough feedback space to cover both the local change and the architectural read effectively (don't cap it to a terse response). Then:
  - If it raises valid objections, fix them. Significant redesign → back to step 1; code changes → back to step 3.
  - If you disagree with an objection, push back once. If it still objects and you're still confident, surface the disagreement to the user for adjudication rather than looping.
  - Each decision it lists that you hadn't flagged either becomes an `AR:` line, which counts as made after the plan, or goes in the end-of-task summary under "Reviewer flagged, judged code", one line each with your reason. None is dropped silently.
  - Either way, give the user a quick summary of the review at the end.

## Architecture review

I review architecture, not code. Your code is usually right, and when it isn't it can be changed, but a structural decision gets harder to undo with every line built on it. So every decision of that kind gets flagged where I'll see it, and the rest I mostly don't read. A decision is architectural if undoing it later means changing something other than the code that made it: persisted data, authored data, users' files or scripts, or other code written against it. If undoing it means editing only the change's own code, however much of that, it's code.

- **Data shape.** A new or reshaped persisted or authored format, schema, wire message or public API (for Dec: the XML dec format, the Recorder output format, and the library's public API); how records reference each other; whether something is authored as data or hardcoded; anything a user would have to rewrite their files for; a change old data needs a migration for. A field old data loads without one is code.
- **Kinds of thing.** What kind of thing something is in the domain model, and whether it adds a second way of doing something the codebase already does one way. Types that appear in data or across an API count however much they share with a sibling; a hierarchy only code sees is code.
- **Where state lives.** Which side of a boundary (client/server, model/presentation, per-instance/process-global) a piece of state lives on, and what crosses that boundary. A field added to an existing home whose kind isn't in question is code.
- **Order.** Scheduling or lifecycle: where work runs in a frame or pipeline, work done at load or startup, work moved onto or off a thread.
- **Conventions.** Something future code must go through or follow to be right, the kind of thing that would earn a line in a CLAUDE file. A helper that code may use or ignore is code.
- **Accepted limitations** that couldn't be lifted without reshaping something code or data already depends on. One that lifting means only adding code goes under Gaps.
- **Rules and pieces.** Bending an architectural rule in a CLAUDE file (where state lives, persistence, concurrency, ranges), however slightly; an exception the rule itself sanctions, such as a range marked `on purpose`, isn't a bend. Adding or removing a subsystem, a dependency, or a rule in a CLAUDE file.

When I asked for the thing, flag only the choices about its shape. Dev tooling's own internals are code, but product code that tooling motivated isn't tooling. When in doubt, flag it as borderline: a borderline flag costs me a line, and a missed one costs a rewrite.

**Nearest siblings.** For a decision about a kind of thing, a home for state or a convention, find the existing kinds the new one most overlaps, and any it's meant to become or be made from, in the code rather than from memory, and say why it isn't one of them. Those siblings are what the line's "Over" names.

**Format.** One line per decision: `AR: <the choice>. Over <the siblings or alternatives>. Wrong if <a concrete future that would break it>.` A borderline one starts `AR: (borderline) `, and the lines go costliest-to-be-wrong first. The "Wrong if" is the part I'm best placed to check, since I often can't list my plans up front but recognize one being contradicted, so it names something that could actually happen, never a generality like "requirements change". From a game, the line that would have caught a real mistake, when fixtures were first built this way and had to be rewritten as `ThingDec`s: `AR: Fixtures are a dec type of their own, FixtureDec, sharing MapSpriteDec with foliage. Over PropFixture on ThingDec, as tiles are, or making them placeables. Wrong if fixtures ever need what a ThingDec carries (spawn rules, items, the editor palette), or some placeables are to become fixtures.`

**Where they go.** In the plan's Decisions. In commits, on the earliest commit that commits to the decision, which under the refactor-first rule is often the refactor; where a decision can land in a small commit of its own (the type, the schema, the registration) ahead of the code built on it, it goes there, so the commit I read is the one I need to. A fixup that changes a decision rewords that commit's `AR:` line (`git commit --fixup=amend:<commit>`). A design doc can hold a decision's reasoning, but the `AR:` line still appears.

**End of task.** A decision that comes up after I approved the plan doesn't stop the work; instead, the summary opens with every `AR:` line that wasn't in the approved plan, whether or not the work was committed, then the "Reviewer flagged, judged code" list from Step 6, then the Gaps, then the rest. When the work stays uncommitted, the proposed commit sequence shows the `AR:` lines each commit would carry.

**Learn from my answers.** When I contradict a "Wrong if", write the intent I gave into the CLAUDE or design file that owns that area, in the same change, so every checkout learns it. When I say a flag was noise or a decision went unflagged, propose an edit to this section.

## Coding Guidelines

Every rule here has exceptions, but they're rare and justified. You can depart from one when you can say why in a line, and you say it where the departure lives: a comment at the site, the commit body, or an `AR:` line if it's architectural. If you can't state the reason, follow the rule. A rule that says "never" or "banned" means its exceptions are rarer still, so flag one with an `AR:` line however small it is.

**KISS / YAGNI / MVP**: Write the simplest code that solves the current problem. Don't build abstractions, features, or speculative generality that aren't immediately needed. Three similar lines are better than a premature abstraction, as long as they could change independently; lines that must change together get one home however short they are (see "Derive, don't hand-list").

**No internal backwards compatibility**: Remove stubs and dead code completely. If something is unused or being replaced, delete it outright — don't leave shims, renamed `_unused` vars, `// removed` comments, or compatibility re-exports behind. The git history is the backwards compatibility. The exception is persisted user data — savegames, user documents, any on-disk format users hold: data written by an old version must still load, however ancient. Dec's published API is the same kind of boundary: removing or changing *published API surface* is a real breaking change for downstream users and belongs under Breaking in the CHANGELOG.

**Persisted formats**: Design them so older files load with no shim — key fields by name, make additions optional, treat lists the format depends on as append-only; a change that can't meet that comes with a migration. Anything the loader refuses, the writer (and any editor) must refuse first: a file that saves fine and then never loads is the worst outcome. Files a human will diff should be diff-stable — stable identifiers rather than positional or encounter-order names, sorted emission, a shape independent of incidental structure — so they diff by what the author changed, not by what moved.

**Error handling**:
- Don't add excessive or preemptive error handling. Trust internal code and framework guarantees; only validate at system boundaries (user input, external APIs, files) — which, for Dec, is exactly where most of the validation lives: XML input, user-supplied types, and Recorder data.
- **Silent error handling is banned.** Never swallow exceptions or ignore error conditions. If something fails, it must be reported (via `Dbg.Err`/the project's logging facility) or thrown. An empty `catch` is a bug.
- **So are silent fallbacks.** Unsupported input is refused with an actionable message, never quietly handled by doing the nearest thing that is supported. A lookup over a closed vocabulary raises on an unknown key rather than guessing; user-authored config rejects keys nothing reads, so a misspelled override can't silently do nothing; a check that can't gather its evidence fails rather than passes.
- **An expected race is not an error.** A stale request the design anticipates — a double-click, a late click under lag, an undo arriving after the stack emptied — is dropped quietly, with a comment at the drop site saying it's expected. Input an honest client can never produce is an error: refuse it and warn.
- **Distinguish bugs from user mistakes** in the diagnostics you emit. A user feeding Dec bad XML or a bad type should get a specific, helpful, recoverable error — not an assertion about Dec's internals. When adding new features, ask: "Can a user trigger this through normal usage?" If yes, report it as a user-facing error with a helpful message.

**Don't hand-wrap lines**: One thought, one line — however long. Editors soft-wrap; you don't need to. Never split a sentence across multiple comment lines (`//`, `/// `, `* `, `#`) to fit a column limit. The only exceptions are:
- **Distinct paragraphs** in a comment: separate with a **blank line** (true paragraph break), not just a `\n`.
- **Structurally-aligned expressions**: one argument per line, one chained call per line, etc. — a structurally-motivated break in a long expression, never a break for character count.

A multi-sentence single-thought comment is still one line. "It reads better wrapped" is not an exception — that's the rule talking. If a comment you're about to write has a newline before the sentence ends, delete that newline. Concretely:
```
// Wrong:
// Dec's Converter types must not surface through discovery: abstract bases
// produce errors in Serialization's scan.

// Right:
// Dec's Converter types must not surface through discovery: abstract bases produce errors in Serialization's scan.
```

**Composition over inheritance**: Prefer building behavior out of small composable pieces (functions, components, properties, modules) over deep class hierarchies. Inheritance is a tool, not a default.

**Data-driven where it pays**: When a category of behavior is open-ended (content, configuration, content variants), prefer data files and a small interpreter over hardcoded code paths. When it's closed and unlikely to grow, just write the code.

**Derive, don't hand-list**: When several places need the same set, order, or convention — what an operation touches and what undo restores, what a panel lists and what the renderer draws, the filename a writer mints and the one a reader expects — compute it once from the real source and build every consumer from it, so they agree by construction. When two pieces of code must agree but genuinely can't share code, a test pins them together.

**No parallel arrays**: Stored state that describes one thing across lockstep-indexed arrays — `rects[i]`, `labels[i]`, `edits[i]` — is one list of a type with those fields. Lockstep collections drift: nothing ties their lengths or order together, so a writer that forgets one leaves the rest describing the wrong element. Exceptions are a layout something outside the code dictates (a library call that takes separate arrays, columnar storage) and a function's scratch (a visited array), which isn't stored state.

**Global mutable state belongs to no instance**: Before making a mutable field static (or global, or a singleton's), ask: if this process held several independent instances at once — sessions, documents, worlds, test cases — possibly on several threads, is this field still correct? If not, it's a parameter or a local; if plumbing it through is tedious, that tedium is the whole point. The test turns on where the value came from, not how long it lives. It passes for load-time-immutable data, caches whose key fully determines their value, and process infrastructure outside the model (logging, profiling, telemetry, command-line options, debug toggles). It fails for anything derived from instance state, however long-lived: accumulators, "A computes it, B reads it" handoffs, latches, dirty flags, pending-work queues, memoized answers the key doesn't capture. The same ban covers mutable fields on anything process-shared — loaded definitions, prototypes, templates, nodes of a shared tree. These bugs surface far from their cause, and in tests as order-dependent failures, since each test gets a fresh instance but not a fresh static.

**Never depend on an unspecified order**: Hash-set and dictionary iteration, reflection member order, directory listings, registries documented as unordered — none may leak into anything observable: assigned ids, serialized output, side-effect order, test expectations. Sort by a stable key first. Indices derived from such an order are fine as a process-local cache key, never persisted or compared across machines. In tests, a fixture that needs "a thing with some property" names one rather than taking the first match.

**State the invariant, not a hook on the transition**: When some state must not exist while a mode is off, enforce it as a check on the condition at each tick or entry point ("mode off and X exists → remove X") rather than as cleanup on the off-transition. The off state is reachable many ways — another actor flips it, a generic toggle bypasses your exit path, saved state loads with it already off, a late event lands after the edge — and an edge hook misses some of them.

**Ranges are half-open**: Any internal range, interval, or rectangle means `[start, end)`, so adjacent ranges don't double-count their shared edge and `[a, b)` ∪ `[b, c)` is exactly `[a, c)`. A function that genuinely needs `[closed, closed]` converts at the call site — not via the range type, shared utilities, or a bool flag. Where ranges partition space, an internal `[closed, closed]` is presumed a bug. Where nothing is partitioned (a tolerance band whose whole point is that both ends count, a join where coincident vertices must meet), a deliberate `[closed, closed]` is allowed, marked `on purpose: <reason>` at the site. That's the general pattern for any rule whose deviations are presumed bugs: an unmarked deviation is the bug, and the exceptions are found by grepping the tag rather than listed in CLAUDE.md, where the list would go stale.

## Commenting

A comment earns its place by saying something the code cannot: a non-obvious "why", a subtle constraint, a surprising choice or tradeoff — or signposting the flow of a long linear process. A one-line summary of what the next chunk of a long function is doing ("Accumulate the asymptotes" over ten lines of dense math) is genuinely useful, and often cleaner than extracting that chunk into a function called exactly once. A comment that restates what the name or a single line of code already makes plain is noise.

**Write for a reader who never saw the old code.** A comment that earns its place only by contrast with a previous version — reassuring that a value isn't what it once meant, noting the code no longer does X, explaining that something is "now" done differently — is history in disguise. The tell: it answers a question a fresh reader would never think to ask (nobody wonders whether a `0` expectation is "really a skip" unless they know it once was). State only what's true now, and delete the rest. The exception is history that constrains the present — a warning against a change someone might actually make ("don't revert this to the double-precision form; it loses the low bits at fixed-point scale") or a deliberate deviation to reconcile later. That is a load-bearing *why*, not nostalgia; the test is whether the history guards against a real regression or merely explains away a non-question. Police this mainly in your own new comments; by the asymmetry below, don't strip others' on suspicion alone.

**Adding — be conservative, but signpost freely.** Don't narrate the obvious: a `bool allowFlips` field needs no `// when false, flipping is disabled`. Reach first for self-explanatory code, and comment the part code can't carry — usually the *why*. The exception is flow signposting in long procedures, where a sparse trail of one-line "what next" headers is a real readability win; use them. One good line beats a paragraph. Don't reference the current task or fix ("added for the Y flow", "handles the case from issue #123"), and generally not callers ("used by X") — those belong in the commit message and rot as the codebase evolves. The exception is a function that exists solely as a hack for one caller's sake: say so, and name the caller.

**Removing — be generous about keeping.** Existing comments are there for a reason. If one is out of date or actively misleading, fix or remove it; otherwise leave it alone, even if it explains the "what" or you wouldn't have written it yourself. The asymmetry is deliberate: conservative about adding your own, generous about keeping others'.

**One explanation, one home.** A substantive explanation belongs in exactly one place: a variable's purpose at the variable, not at every site that assigns it; a function's purpose at the function, not at every call point. Copies drift — silently, and in the direction that costs you, because the copy that grew the extra clause is rarely the one you read. The home has to be a site that actually *owns* the fact: "we deliberately poll this every frame to keep the stroke alive" is the calling tool's choice, not the input helper's, and parking it on the helper makes it false for the callers that don't do that. Most bad picks come from moving a caller's policy onto the callee like that: check the other callers before you move anything, and if they'd disagree with the comment, it isn't theirs. When the same paragraph wants to be in two places, that's usually a code duplication telling you about itself — collapse the code: one function, one comment.

**Pointers are an addendum, never a replacement.** A complete, site-specific comment comes *first*, then an appended `See CLAUDE-X.md "Section"`. Point at a stable named section in a markdown doc, not at another source file: a bare "see `OtherType.Member`" makes the reader leave to learn anything at all, and rots the moment that member moves. If a long explanation genuinely serves several code sites, its home is a `CLAUDE-*.md` section and each site keeps its own local half.

**Before deleting a duplicate, diff the copies** — code or comment. They have usually drifted, and the survivor you picked is often missing a clause. Fold what's unique into the survivor, or leave both. That drift is the argument for the rule, not an exception to it.

**Not duplication** — leave these repeated: doc comments (`///`, docstrings, JSDoc) on distinct public members, which are per-member IDE tooltips; vendored doc text mirroring upstream; and short one-line flow signposts in parallel implementations, where a cross-reference costs the reader more than the repetition does. Identical doc blocks on two near-clone *types*, though, are evidence the types should share an implementation — that's the code-collapse case wearing a doc comment.

**Local patches to vendored code** are wrapped in a project-tagged pair of comments carrying the **same** short description — `// XX BEGIN - Fix: <description>` … `// XX END - Fix: <description>` — so patches can be grepped as pairs and reapplied on the next upstream merge.

## Subsystem Docs

Projects that grow `CLAUDE-<topic>.md` files for individual subsystems: a subsystem doc holds the cross-cutting rules (invariants no single file owns) and a map of where things live; per-function detail lives in comments at the code, and the doc points at the file or type rather than restating it. Write down what a future reader would otherwise rediscover the hard way: edge cases knowingly accepted (with their cost, so nobody "fixes" them), alternatives evaluated and rejected (with the reason, so they aren't proposed again), what a mechanism *actually* guarantees, gaps included, and deferred work.

## Naming

- **PascalCase**: Public members, types, static fields (including private statics — `Database.Lookup`).
- **camelCase**: Private/protected instance fields, parameters, locals.
- **Interface prefix**: `I` (e.g., `IRecordable`).
- **Category-instance prefix**: When a name combines a category with an instance, put the category first so related names group alphabetically and the category reads as the classification. `ConverterString`, `ReaderXmlDec`, `WriterNode`, `AttackStart()` — not `StringConverter`, `XmlDecReader`, `StartAttack`. The category is the "kind of thing"; the instance is the specific variant. Apply this to types, functions, files, and config keys alike.
- **Test method names** use `_` to separate distinct phrases — subject, case, expectation (`Sqrt_NegativeInput_Throws`) — and run together when there's only one phrase (`DoesTheThing`). The underscore is standing in for a namespace; it groups a file's tests by what they're about.

## C# Style

`.editorconfig` is authoritative and already encodes most of this; these are the rules worth stating out loud.

**Always use braces**: Always include `{}` for `if`, `else`, `for`, `foreach`, `while`, etc., even for single-line bodies.
```csharp
// Good
if (condition)
{
    return;
}

// Bad
if (condition) return;
if (condition)
    return;
```

**Avoid expression-bodied members (`=>`)**: Prefer block bodies with explicit `return` statements for methods and properties. Expression bodies obscure control flow. (Some older code uses `=>` for trivial property forwards; don't propagate it, and don't churn it out either.)
```csharp
// Good
public int GetValue()
{
    return value;
}

// Bad
public int GetValue() => value;
```

**Usings**: All `using` directives must be explicit and alphabetized at the top of each file.

### Build Settings and Pitfalls

**Member hiding is a build error**: set `<WarningsAsErrors>CS0108;CS0114</WarningsAsErrors>` in each project. A member that meant to override but hides instead is a silent dispatch bug.

**Serialized coroutine/iterator state** (projects that save it): a local whose scope spans a `yield return` can be hoisted into the compiler-generated state machine and then gets serialized with it. Confine locals that must not be captured (component references, handles) to a bare `{ }` block that closes before the `yield`.

**`[ThreadStatic]` doesn't rescue global state** (see "Global mutable state belongs to no instance" above): when one thread serves many instances over its life, thread-local is still cross-instance. It is for scratch buffers cleared on entry and abandoned before returning, never for carrying a value from one top-level call into the next.

### Default Parameters and Overloads

The deciding axis is the *nature of the parameter*, not the mechanism. A default parameter is the right tool for a conceptually optional thing; an overload is for a signature that is genuinely different, not "a default parameter wearing a funny hat."

- **A new parameter the function genuinely needs is mandatory.** Add it without a default and update the call sites. Don't reflexively give every new parameter a default value just to avoid touching callers — that's the main thing this rule exists to prevent.
- **A default value is for a *conceptually optional* parameter** — one with a principled "absent" value: a nullable callback or override (`Action onDone = null`, `Func<Type, object> factory = null`), or a natural identity like `double steepness = 1.0`. It is *not* for an arbitrary tuning constant that merely happens to suit most callers — something like `attemptsPerIteration = 30` should be mandatory or a named constant, not a default.
- **Overloads are for genuinely different signatures** — different parameter *types* or *shapes* that can't collapse into one signature (`Lerp(float …)` vs `Lerp(double …)`; `From(Vector2)` vs `From(float x, float y)`), or a meaningfully different operation. Do not write an overload pair whose only difference is that one omits a trailing optional argument — use a default parameter instead.
- **A behavior-switching bool may be a default-`false` parameter only when it's a rider on the same operation** — the result is the same kind of thing, the flag just tweaks a side aspect, and it's almost always off. When the flag changes *what the function fundamentally means* — the question it answers — it shouldn't be a flag: make it a separate, differently-named function, or handle it at the call site. Name any split function category first, per Naming.
- **Hard exception**: compiler-attribute parameters (`[CallerFilePath]`, `[CallerLineNumber]`, `[CallerMemberName]`) must be default parameters — there is no overload form, so these don't count against the rule.

## Critical Rules

1. **Always use absolute paths** in file operations. Relative paths break under tooling that runs from a different working directory than expected.
2. **Never write intermediate results to a fixed shared path** (`/tmp/before.txt`); use the session scratchpad or `mktemp -d`. Several agents and worktrees can be partway through the same procedure at once, and a shared filename means one silently reads another's output — worse than not checking, because the result still looks like an answer.

## Tone for Updates

Match response length to the task. A simple question gets a direct answer, not headers and sections. End-of-turn summaries should be one or two sentences — what changed and what's next — after any lists "Architecture review" asks the end of a task to open with. Don't narrate internal deliberation; state results and decisions directly. Brief is good; silent is not. Brevity is for prose: content the workflow asks for (the review summary, the "Architecture review" lists, a proposed commit sequence) isn't padding, so give it in full, tersely.

## Project Overview

Dec is a C# library for declaring game asset types in XML. It includes:
- Extensive error reporting and recovery
- Reflection-based design to minimize boilerplate
- A serialization system for savegames
- Support for circular references and complex object graphs
- Multi-target support (library: netstandard2.1, .NET 6.0 through 11.0; tests: also .NET Core 3.1)

## Key Commands

### Building
```bash
# Build entire solution
dotnet build
dotnet build -c Release

# Build for specific framework
dotnet build -f net6.0
```

### Testing
```bash
# Run all tests
dotnet test

# Run tests for specific framework
dotnet test -f net6.0

# Run with code coverage
dotnet test -f net6.0 --collect:"XPlat Code Coverage" -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Format=opencover

# Run a single test
dotnet test --filter "FullyQualifiedName~TestClassName.TestMethodName"
```

### Documentation
```bash
# Install docfx globally (first time only)
dotnet tool install --global docfx

# Build documentation
docfx doc/docfx.json

# Build and serve locally
python doc/doc.py --serve
```

### Package Creation
```bash
dotnet pack src/dec.csproj -c Release
```

## Architecture Overview

`ARCHITECTURE.md` has the detailed serialization walkthrough and the threading contract; read it before touching Serialization, Recorder, or anything concurrency-adjacent.

### Core Components

1. **Dec Base Class** (`src/Dec.cs`): Base class for all declarative data types. Each Dec has a unique `DecName` identifier.

2. **Parser System** (`src/Parser.cs`, `src/ParserModular.cs`): Loads XML data into Dec instances. The public `Parser` class is a facade over `ParserModular` which supports modules for modding.

3. **Database System** (`src/Database.cs`): Global registry for all Dec instances. Provides type-safe access via `Database<T>`.

4. **Serialization Core** (`src/Serialization.cs`): Converts between XML and C# objects using recursive descent pattern. Uses `ReaderNode`/`WriterNode` abstraction to separate format from logic.

5. **Recorder System** (`src/Recorder.cs`): Unified API for serialization/deserialization of complex objects. Supports shared references and custom factories.

6. **Converter System** (`src/converter/`): Handles serialization of third-party types:
   - `ConverterString`: Simple string-based conversion
   - `ConverterRecord`: Uses Recorder API for complex types
   - `ConverterFactory`: Full control over object creation

7. **Static References** (`src/attributes/StaticReferences.cs`): Auto-populates static fields with Dec references after parsing.

8. **Index System** (`src/attributes/Index.cs`): High-performance integer-based indexing for collections.

### Key Design Patterns

- **Type-Driven Design**: Heavy use of reflection for automatic serialization
- **Recursive Descent**: Serialization system recursively processes nested structures
- **Static Registry**: Database classes act as global registries
- **Factory Pattern**: Multiple levels of factory support for custom object construction

### Data Flow

1. XML files → Parser → Serialization → Dec instances → Database registration
2. After loading: Static references filled → setup DAG (ConfigErrors/PostLoad plus [Dec.Setup] functions, ordered by [Dec.SetupAfter]/[Dec.SetupBefore])
3. For serialization: Objects → Recorder → Serialization → XML output

## Testing

Run the full test suite on every change, not just the tests you think are related. A watch mode or fast subset is fine during the inner loop, but the final pre-commit step is the full run.

Write tests against the *seam* you actually want to defend — pure functions, deterministic state machines, parsers, classifiers — and don't retrofit unit tests around UI, rendering, or process-orchestration code that has no testable seam. For those, say so explicitly when reporting status, and rely on a smoke run instead of pretending coverage you don't have — ideally one you can drive yourself: a script or harness that runs the real app on throwaway data, acts on it, and captures what's on screen (headless browser screenshots, a game under a headless compositor), so a visual check doesn't need a human. Integration tests against real dependencies (databases, brokers, container runtimes) are usually worth the slowness over mocks: mocks pass when the contract drifts, real dependencies fail loudly. When mocking is unavoidable, mock at the *outermost* boundary you reasonably can. Where tests live in a parallel tree, mirror the source layout; a test spanning layers goes where its assertions point.

**Logged errors are failures.** Set the harness up so any unexpected error- or warning-level log fails the test; a test that expects one declares it. Right output plus logged errors is not working.

**Checking what runs.** A suite reports failures, not absence: a test that stops being discovered — a renamed class, a lost attribute or marker, a namespace change, an item that left a parameterized sweep — leaves the run green precisely because it no longer executes. The case count is a weak tripwire; offsetting changes cancel. For any change that could plausibly move discovery, diff the sorted test listing from before and after: identical listings mean *no* case moved, not merely the same number. Predict the diff before you look — a wrong prediction means your model of the suite is wrong, which is worth more than the number.

**Test code, not content.** A test about a mechanic builds its own fixture data rather than reaching for shipping content that happens to exercise it; shipping data changes for reasons unrelated to the mechanic, and a test coupled to it fails for a reason nobody cares about. But each stand-in is *structurally* faithful to the production data it replaces — inherited fields, tags, the properties the code under test reads — because the shortcuts are what bite: a stand-in missing a tag makes tests pass while covering less. Give test-only data a distinctive prefix, and remember that test data added to a shared registry joins every sweep over that registry.

**Validate authored data at load, not in a test** (data-driven projects). "Did someone write this data file correctly" belongs in a load-time validator on the data type, which reports at load to whoever broke it rather than in CI afterwards. A validator states a rule over a *type*; an assertion about one named instance ("the spawn point must be placeable") is a test, since a validator naming it hardcodes content into the type's code. A test that loads every data file in the repo, referenced or not, so the validators see them all, is cheap and worth having.

**Don't test that the framework works.** Before asserting that some derived value got computed, ask whether any input or authored data could make it wrong. If the only thing that can fail an assertion is a library or the test runner no longer functioning, it isn't worth writing — when the library breaks you get a screenful of red errors anyway.

**Global state in tests**: a test that touches process-global state resets it in setup as well as teardown. Serializing tests only prevents *concurrent* interference; a teardown-only reset leaves the test at the mercy of whatever earlier test leaked.

**Enforce forgettable conventions with meta-tests.** When a convention can be broken silently — an attribute every X must carry, a field every serializer must cover, a registration every type needs — write a test that enumerates the relevant types and fails on any that break it.

**Don't pin user-facing copy in tests.** Test text-producing logic relationally: assert outputs are non-empty, distinct across states that should read differently, equal across states that should read the same; exact match only for sentinels like `""`. This lets copy be rewritten without touching tests. Exact-match assertions remain correct when the exact output *is* the contract — which covers most of Dec, since serialized XML and parse results are exactly that — or the string is fixture data the test authored; this rule is about production copy shown to end users, which for Dec mostly means error-message text. Apply when writing or modifying tests; don't mass-convert existing tests unless asked.

### NUnit

- **Fixtures compose; they don't inherit environments.** A heavy per-test environment (a world, a database, a session) is an `IDisposable` acquired with `using var` inside the tests that need it, not a fixture base class — a test that needs one takes one, and a test that doesn't, doesn't. A thin shared base for `[SetUp]` and the logged-errors-fail-the-test hook is fine.
- **Test namespaces don't shadow production ones.** Give test-tree namespace leaves a suffix (`Tests.PhysicsT`, not `Tests.Physics`): C#'s enclosing-namespace lookup means an unsuffixed `Tests.Physics` captures every reference to the production `Physics` namespace inside those files. Shared helpers live in the parent test namespace, which child namespaces see unqualified.
- **`[NonParallelizable]` goes on the method *and* the fixture** when a base class sets `[Parallelizable(ParallelScope.All)]` and the test touches process-global state: neither alone holds back every case, because a parameterized method's cases (`[TestCase]`, `[Values]`) sit in an implicit suite the method attribute doesn't reach ([nunit#3371](https://github.com/nunit/nunit/issues/3371)). Enforce it with a meta-test.
- **Checking what runs**: `dotnet test --list-tests | grep -E '^    ' | sort` gives the listing to diff (per "Checking what runs" above). It includes `[Explicit]` cases, which the default run skips, so its count legitimately differs from the run's.

### Testing Structure

- `/test/unit/`: NUnit-based unit tests
- `/test/integration/`: Integration tests
- `/test/integration_unified/`: Additional integration tests
- `/test/wasm/`: the WebAssembly cells, run by `util/wasm/run.py`; see its README. A test needing something a wasm runtime lacks (runtime compilation, threads, a deep stack) calls `DecUtilLib.Capabilities.Require` rather than checking the platform or ignoring itself, so each cell's skips are declared and a misdetection fails instead of skipping.
- Test naming convention: `dec-test-{type}.csproj`
- Uses NUnit 3.14.0 with Coverlet for code coverage

## Important Notes

- Warning suppressions in .csproj files: CS0649, NU1902, NU1903
- Development is demand-driven - the repo may be idle between feature requests
- Dual-licensed under MIT and Unlicense
- Example game "Legend of the Amethyst Futon" in `/example/loaf/`
