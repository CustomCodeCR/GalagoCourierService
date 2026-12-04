# Dhole mandatory rules

Use Semantic Versioning and central manifest; never develop directly on develop/master; stage and validate before production promotion. Do not modify main or deploy production without authorization. Use CustomCodeFramework, CQRS, PostgreSQL, durable Outbox/Inbox, Redis Streams, SignalR, scope-based JWT and REST reconciliation. No PII in realtime messages or committed configuration. Require CI status checks and update CHANGELOG, version.json and assembly metadata. Reuse DH components in frontend.
