# GalagoCourierService

Candidate 0.3.1 — Miami locker administration, modeled on DholeConfigService (layered .NET 10, CustomCodeFramework API/CQRS and Redis Streams, EF Core/PostgreSQL, separate worker).

## API (authenticated, scopes required)
- GET /api/courier/miami-lockers?page=1&pageSize=25&search=...
- GET /api/courier/miami-lockers/{id}
- GET /api/courier/miami-lockers/hacienda/lookup?identificacion=...
- POST /api/courier/miami-lockers — assignment, unique identification, PostgreSQL transactional counter, email queued in same transaction.
- PUT /api/courier/miami-lockers/{id}?revision=1 — optimistic concurrency.
- GET /api/courier/miami-lockers/{id}/pdf — PDF download.
- POST /api/courier/miami-lockers/{id}/notifications?operationId=<uuid> — explicit resend; reuse operationId on retries.

The locker code is CF followed by an unpadded numeric counter. Automatic allocation is disabled initially. Administrators import historical codes in batches of up to 500 (no assignment emails); then GET /api/courier/miami-lockers/sequence and PUT the desired nextNumber, expectedNextNumber, reason to activate. POST /api/courier/miami-lockers/historical-import accepts {rows:[{lockerNumber,data}],reason}. Codes cannot decrease or be reused; explicit imports close after activation. The database row lock serializes imports, configuration and allocation. Sequence changes are audited locally. Historical identifiers must be unique. One locker per normalized ID is an initial business assumption. Executive is free text. Miami/Florida fixed, ZIP per address. USA warehouse address and phone must be supplied by authorized caller; no real client or warehouse data in source.

Configure Postgres__ConnectionString (dedicated Courier database), Auth__Jwt__Issuer/Audience/SecretKey from authorized Auth configuration, Redis__ConnectionString. Run migration via API with Database__ApplyMigrations=true once before starting worker. Do not enable migration against another service's database. Notification event follows the actual DholeNotificationsService Redis contract, including contentBase64 and idempotencyKey. The PDF is a text-based first version, inspired by the assignment document; no production logo or contact details embedded. Email delivery is asynchronous; queued does not mean sent.

Realtime outbox emits only resource invalidations, no customer personal data. The Inbox table is reserved for incoming consumer integration; no inbound event is required for initial API. Gateway/SignalR consumer, Auth scopes, central audit events/manifest and UI are not included in this candidate. Failed events after five attempts need an operations/reconciliation path. No production workflow enabled. Verify CI, PostgreSQL migration, package permissions and staging before promotion. Coordinated ecosystem candidate 1.189.0; staging and live realtime integration are pending.

Branches: develop staging, master production, feature branch for development.

## Deployment
Add COURIER_DB=galago_courier, COURIER_HTTP_URL=http://courier-api:8080, COURIER_DATABASE_APPLY_MIGRATIONS=true to each protected environment. Set COURIER_WEB_ORIGIN to the environment's actual browser origin. DholeSystem compose uses existing isolated PostgreSQL, Redis and JWT variables. API and workers have no published host ports. /ready checks the locker sequence in PostgreSQL. Staging workflow provisions only galago_courier. Production workflow is manual; promote only after verified staging.

Realtime resources: courier.miami-locker (owner scope), courier.sequence (administrator only), module.courier (reauthorized against original resource on every delivery). Stable outbox event IDs are used for client deduplication and REST reconciliation.

Administrative endpoints require the appropriate `courier.miami-locker.sequence.read`, `courier.miami-locker.sequence.manage` or `courier.miami-locker.import` scope AND a superuser role. Operational roles do not bypass authorization. PDF shares read permission.
