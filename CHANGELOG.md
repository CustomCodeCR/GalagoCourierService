## 1.0.4 - 2026-12-15 (candidate)

- Align component and native build metadata with coordinated Dhole 7.9.5 recovery; preserve existing application behavior and require CI/staging before production promotion.

## 1.0.3 - 2026-12-15 (candidate)

- Record explicit production promotion authorization for the Courier release requested on 2026-12-15. Preserve the exact successful develop tree check, required staging jobs, manual approval for dispatch, and production environment controls. CI and staging pending; no business logic changes.

## 1.0.2 - 2026-12-13

- Align HTTP/1 and HTTP/2 request header limits with the bounded 128 KiB granular JWT budget used by Gateway and Auth. Retain all existing authorization, realtime and request body limits. CI/staging pending.

## 1.0.1 - 2026-12-13 (reconciliation candidate)

- Reconcile the master 0.9.4 customer-only baseline with 13 granular locker permissions and independent sequence, import, notification and realtime subscription policies. Retain existing business logic, administrative guards, outbox and CI; staging pending.

## 1.0.0 - 2026-12-12 (partial candidate; not deployable)

- Breaking authorization candidate: 13 independent Courier endpoint policies, retaining existing administrative guards, outbox, concurrency and REST contracts. Requires coordinated Auth and GalagoWeb rollout, CI and staging.

## 0.9.4 - 2026-12-07 (candidate)

- Record explicit production promotion authorization for the customer-only assignment email release. Preserve exact successful staging tree verification and environment controls. No application, PDF, email layout or recipient changes from 0.9.3.

## 0.9.3 - 2026-12-07 (candidate)

- Send Miami locker assignment emails exclusively to the customer (or explicit test recipient), without CC or BCC. Preserve the PDF, HTML, durable outbox and idempotency. Regression coverage for normal and test notifications.

## 0.9.2 - 2026-12-06 (candidate)

- Copy ventas2@cargalotodousa.com in CC on Miami locker assignment emails, including explicit test and resend flows. Use the existing Notifications payload.cc contract; keep the customer as the sole primary recipient, PDF attachment, sequence isolation and idempotency.

## 0.9.1 - 2026-12-05 (candidate)

- Remove the email row from the shipping address table, keep support contact in the footer, and publish a validated PDF inside the canonical Notifications payload for real and test assignments. Preserve the approved DOCX, durable outbox, idempotency and historical numbering.

## 0.9.0 - 2026-12-05 (candidate)

- Allow authorized administrators to test the assignment email and approved PDF using a visibly invalid CF-PRUEBA code. Enqueue only the notification with a stable retry key; never persist a locker, touch its sequence, close historical import or publish a locker change.

## 0.8.3 - 2026-12-05 (candidate)

- Send a complete branded CargaloTodo HTML assignment email with copyable bilingual shipping fields, highlighted CF, PDF attachment notice and WhatsApp contact. Encode all dynamic fields and preserve the existing outbox, Notifications SMTP and exact approved PDF template.

## 0.8.2 - 2026-12-05 (candidate)

- Replace manual PDF text rendering with the approved CargaloTodo v2 DOCX, including branded header, highlighted locker code, bilingual copyable address fields, refined customer instructions and shared download/email rendering. Embed the exact approved template and convert with isolated LibreOffice profiles. Validate actual PDF text in CI; staging verification pending.

## 0.8.1 - 2026-12-04 (candidate)

- Accept normalized historical Excel headers (Código CF, Nombre normalizado, Identificación, Teléfono, Correo electrónico) as well as the original Dynamics export. Preserve historical CF values, contact mapping, duplicate quarantine and durable Hacienda enrichment; no automatic email or sequence activation.
- Parameterize the XLSX regression test for both header formats.

## 0.8.0 - 2026-12-04

- Preview and import Dynamics XLSX historical lockers using the existing import scope and migration mode; preserve CF codes including leading zeros and quarantine ambiguous duplicate codes.
- Accept historical accounts with missing contact or identification information; never generate new historical codes or send assignment emails during migration.
- Resolve valid historical identifications through a durable, throttled Hacienda worker; retain uppercase source names on missing/invalid identification or lookup failure and emit realtime invalidations.
- Preserve existing automatic numbering and manual duplicate-identification safeguards.

## 0.7.2 - 2026-12-04

- Normalize only customer locker names to uppercase on entry, Hacienda lookup, and persistence.
- Keep historical import and sequence safeguards unchanged until migration conflicts are resolved.

## 0.7.1 - 2026-12-04 (candidate)
- Record explicit master promotion authorization; retain exact successful staging tree requirement. No business logic changes.

## 0.7.0 - 2026-12-04 (candidate)
- Default editable US shipping details and SJO account on creation; optional editable city/state, preserve legacy imports. Add revision-checked soft deletion and realtime invalidation. Complete assignment PDF/email contact and shipping instructions. Preserve the monitoring release and worker health. Staging validation pending.

## 0.6.0 - 2026-12-04 · DH-20261204-GALAGO-MONITORING-1930

- MINOR: expose internal worker readiness based on completed outbox cycles; report failed/stalled batches as unhealthy, without exposing event or customer data. No schema change. CI/staging pending.

## 0.5.1 - 2026-12-04 (candidate)
- Restore isolated Courier production promotion on an authorized master release with exact successful staged tree verification, retain environment approval and explicit manual approval for dispatch. Verify the public Gateway and Courier origin readiness/version and protected paths. No schema or data changes.

## 0.5.0 - 2026-12-04 (candidate)
- Add independent optional SJO account with normalized format, additive migration, historical import, search and assignment PDF/email suite formatting. Preserve CF sequence, existing records, scopes and realtime invalidations.

## 0.4.0 - 2026-12-03 (candidate)
- Require explicit sequence read, manage and historical import scopes in addition to superuser restriction; retain all operation scopes.

# Changelog

## 0.3.1 - 2026-12-04 (candidate)
- Align locker invalidations with Notifications owner-authorized resource contract; emit sequence configuration and import invalidations transactionally. Add protected lightweight realtime access endpoint.

## 0.3.0 - 2026-12-04 (candidate)
- Docker API/worker images, isolated database provisioning and staging deployment workflow; shared Auth JWT, readiness endpoint and Gateway configuration.

## 0.2.0 - 2026-12-03 (candidate)
- Administrator-configurable CF sequence following Operations IDTRA expected-number and reason safeguards.
- Explicit historical import mode, automatic allocation disabled until activation, transactional allocation and sequence audit; suppress assignment emails for imports.

## 0.1.2 - 2026-12-03 (candidate)
- Use CF plus the unpadded automatic locker number across API, PDF, email and search.
- Advance PostgreSQL identity to at least 10848 without resetting existing assignments; add sequential/concurrent allocation and notification tests.

## 0.1.1 - 2026-12-03 (candidate)
- Align frozen EF Core migration snapshot with PostgreSQL model; preserve migration validation.

## 0.1.0 - 2026-12-03 (candidate)
- Initial Miami locker API, taxpayer lookup, PostgreSQL schema, audit metadata, PDF assignment and notification outbox.
- Redis Streams publisher and scoped API; integration with Gateway, Auth, SignalR and central release manifest pending validation.
