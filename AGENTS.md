# Universal AI Agent Standards and Repository Health

This document is the root operating contract for AI agents working in this repository.

## 1. Git Commit Standards

Use Conventional Commits.

- Format: `<type>(<scope>): <description>`
- Use the imperative mood.
- Keep type and scope lowercase.
- Split unrelated refactor and feature work into separate commits.
- Keep commits authored by the authenticated user only and do not add co-authors.
- Use lowercase branch prefixes such as `feature/`, `fix/`, `chore/`, `docs/`, `refactor/`, `test/`, `perf/`, or `research/`.
- Include an issue number in the branch name when one exists.
- Keep review and remediation on the current PR head branch.

Common commit types:

- `feat`: user-facing functionality
- `fix`: bug fixes
- `docs`: documentation-only changes
- `refactor`: internal structure changes without new behavior
- `test`: test additions or corrections
- `chore`: repository or dependency maintenance
- `ci`: workflow and pipeline changes
- `perf`: performance improvements
- `tool`: internal automation or developer tooling

## 2. Testing Standards

- Prefer behavioral tests over mock-only interaction tests.
- Every test should fail when the target logic is removed or broken.
- Focus assertions on state changes, outputs, and edge cases.
- Do not add pass-through tests for code with no internal logic.
- If a unit test needs more than three mocks, stop and consider an integration test or a refactor.

## 3. Automation Standards

Repository automation should be implemented as C# file-based apps.

- Run automation with `dotnet run --file <script>.cs -- <args>`.
- Avoid Bash and PowerShell scripts in the repository.
- Use top-level statements and keep scripts cross-platform unless the task is inherently Windows-only.

## 4. Modern C# Guidance

- Prefer concise modern C# syntax when it improves readability.
- Use collection expressions where they fit naturally.
- Use primary constructors for DI-oriented types when the surrounding code also uses them.
- Use expression-bodied members for truly simple one-line members.
- Keep null-state handling explicit and compatible with nullable analysis.

## 5. Agent Pre-Flight Check

Before finalizing work, verify the following:

1. The change addresses real behavior instead of mock interactions alone.
2. New automation is implemented as a `.cs` file-based app when automation is needed.
3. The code uses current repository conventions instead of legacy patterns.
4. Proposed commits follow Conventional Commits.
