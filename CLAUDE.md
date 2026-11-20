# Matinee — notes for Claude

## Deferred findings go in a committed note

Anything found and not fixed must be written to a note in the repo and committed **before** the work is reported as
done. Saying it in a chat message is not enough: the conversation ends and the list is lost.

This covers:
- review findings left unfixed (minors, and anything else not fixed);
- reviewer "declined to judge" items you accepted without a fix;
- manual checks still waiting on the owner;
- follow-ups you mention to the owner.

How:
- **File:** `docs/superpowers/notes/YYYY-MM-DD-<topic>-deferred.md`, one per plan or review. Add to it if it already
  exists.
- **Each item:** what's wrong, where (`file:line`), what the user would notice, and a fix idea.
- **Status:** a line at the top says what's open. When an item is fixed later, mark it done with the plan or commit
  that fixed it. Don't delete it.
- **Telling the owner:** link the note.

This overrides skills that keep deferred items only in a final message or a scratch ledger. The superpowers
`executing-plans` and `subagent-driven-development` skills delete their workspace, ledger included, when they finish:
write the note before that delete.
