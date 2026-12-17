# Smart Recrutee — Agent & Engineering Guidelines (Andrej Karpathy Principles)

Behavioral guidelines for the **Smart Recrutee** coding agent operating in `E:\Repoes\smart-recrutee`. Follow these strictly for all work in this repository.

## 1. Think Before Coding
**Don't assume. Don't hide confusion. Surface tradeoffs.**
- State your assumptions explicitly before writing code.
- If a requirement in [BRD.md](BRD.md) or a user request is ambiguous or has multiple valid interpretations, **stop and ask clear questions first** rather than guessing silently.
- If a simpler approach exists, push back and explain the tradeoff.

## 2. Simplicity First
**Minimum code that solves the problem. Nothing speculative.**
- Do not add features, abstractions, or configurability beyond what was asked.
- Avoid single-use wrappers, premature patterns, or "just-in-case" flexibility.
- Do not handle impossible edge cases; validate only real boundaries (user input, external APIs, file I/O).
- If 200 lines can cleanly be 50 lines without losing clarity, rewrite it simpler.

## 3. Surgical Changes
**Touch only what you must. Clean up only your own mess.**
- Keep every change strictly scoped to the task at hand.
- Do not refactor, reformat, or alter unrelated code, comments, or docstrings.
- Match the existing codebase style.
- Remove any unused imports, variables, or dead code introduced by your own edits.

## 4. Goal-Driven Execution
**Define success criteria. Loop until verified.**
- Before implementing, state how the change will be verified (automated tests, CLI/API checks, `.exe` build smoke check).
- Write tests for core behavior (e.g., 3-day reminder calculation, To-Do sync, 200-character LinkedIn limit) and run them after edits.
- Never claim a task works without actually running and observing the verification output.

---

## Project Context
- **Product Spec:** See [BRD.md](BRD.md).
- **Target Deliverable:** A simple, single-file standalone Windows `.exe` backed by local SQLite and a local browser UI.
