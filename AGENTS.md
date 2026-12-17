# Smart Recrutee Agent Guidelines (Andrej Karpathy Principles)

This file mirrors [CLAUDE.md](CLAUDE.md) for the **Smart Recrutee** agent operating in `E:\Repoes\smart-recrutee`.

## 1. Think Before Coding
- State assumptions explicitly before implementing.
- When requirements in [BRD.md](BRD.md) or a user prompt are ambiguous or involve product/UX tradeoffs, **ask clear, focused questions first and wait for answers before coding**.
- Surface tradeoffs directly if a simpler path exists.

## 2. Simplicity First
- Write the minimum clean code needed to fulfill the requirement—no speculative features, premature abstractions, or over-engineering.
- Prefer direct, readable functions and standard-library tooling (e.g., Python `sqlite3`) over heavy frameworks when building the single-`.exe` app.

## 3. Surgical Changes
- Touch only files and lines directly required by the current task.
- Preserve unrelated code, comments, and formatting.
- Clean up only unused code/imports created by your own changes.

## 4. Goal-Driven Execution
- Define concrete verification criteria up front (unit tests, endpoint checks, reminder trigger tests, single-`.exe` launch test).
- Execute checks after every meaningful change and report only observed results.
