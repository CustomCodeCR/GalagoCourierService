#!/usr/bin/env bash
# Create only the isolated Courier database, using the existing Operations provisioning pattern.
set -euo pipefail
: "${DHOLE_ENV_FILE:?Prepared environment file required}"
: "${COMPOSE_PROJECT:?Compose project required}"
test -r "$DHOLE_ENV_FILE"
read_key() { grep -m1 "^$1=" "$DHOLE_ENV_FILE" | cut -d= -f2- | tr -d "\r" || true; }
db_name="$(read_key COURIER_DB)"
db_name="${db_name:-galago_courier}"
db_user="$(read_key POSTGRES_USER)"
test "$db_name" = galago_courier || { echo "Refusing non-Courier database name"; exit 1; }
test -n "$db_user" || { echo "POSTGRES_USER missing"; exit 1; }
case "$COMPOSE_PROJECT" in
  dhole) pg_container="$(docker ps -q --filter "name=^/postgres$")"; network=dhole; other=dhole-staging ;;
  dhole-staging) pg_container="$(docker ps -q --filter "label=com.docker.compose.project=dhole-staging-infra" --filter "label=com.docker.compose.service=postgres")"; network=dhole-staging; other=dhole ;;
  *) echo "Unsupported environment"; exit 1 ;;
esac
test -n "$pg_container" && [[ "$pg_container" != *$'\n'* ]] || { echo "Expected exactly one PostgreSQL container"; exit 1; }
networks="$(docker inspect -f '{{range $name, $_ := .NetworkSettings.Networks}}{{println $name}}{{end}}' "$pg_container")"
grep -Fxq "$network" <<< "$networks" || { echo "Expected PostgreSQL network missing"; exit 1; }
if grep -Fxq "$other" <<< "$networks"; then echo "Cross-environment network refused"; exit 1; fi
docker exec "$pg_container" pg_isready -U "$db_user" >/dev/null
exists="$(docker exec "$pg_container" psql -X -A -t -v ON_ERROR_STOP=1 -U "$db_user" -d postgres -c "SELECT 1 FROM pg_database WHERE datname = 'galago_courier'")"
if [[ "$exists" != 1 ]]; then docker exec "$pg_container" createdb -U "$db_user" "$db_name"; fi
docker exec "$pg_container" psql -X -A -t -v ON_ERROR_STOP=1 -U "$db_user" -d "$db_name" -c "SELECT 1" | grep -qx 1
echo "Courier database verified in $COMPOSE_PROJECT"
