# ADR-0008: Key rotation is create-new plus delayed revoke

**Status:** accepted

## Context
Passport's API key service can create, list, validate and revoke keys but has no rotate operation. Rotating a key that clients use must not cause downtime.

## Decision
`RotateAsync(tenant, keyId, grace)` creates a new key with the same name, stores a `PendingRevocation` for the old key with a due time, and returns the new plaintext once. A `KeyRevocationSweeper` runs every minute and revokes keys whose time has come. The UI uses a 24-hour grace period. Only a hash of a key is stored, so plaintext is shown once, at creation or rotation.

## Rejected
- **Immediate revoke:** forces a coordinated cut-over.
- **Keeping the same secret and changing it in place:** not possible with hashed keys.

## Consequences
- Two keys are valid during the grace period; a leaked key can still be revoked at once from the keys page.
- If the sweeper is down, old keys outlive their grace period until it runs again. It is idempotent and catches up.
