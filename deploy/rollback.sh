#!/usr/bin/env bash
# Goes back to the previous build and the database copy taken by update.sh.
# Usage (from this folder): ./rollback.sh <previous-commit-sha> [--yes]
# It restores the copy that update.sh made when it installed the build now running
# (the name carries that build's SHA), and refuses if there is none.
#
# A rollback is a security event. Everything people did after the copy is lost,
# and sign-in links and sessions made since could otherwise still work. So this
# script also:
#  - sets a new Auth__TokenKey in .env. Sign-in links are stored only as a keyed
#    hash of the link under that key, so every unused link stops matching.
#  - deletes the Data Protection keys. A session cookie and the antiforgery token
#    are protected with those keys, so every cookie in every browser stops being
#    readable and everyone must sign in again. (The restored database also no
#    longer holds the sessions created after the copy.)
#  - re-applies, with cleanup.sh and before anything starts, what was removed after the
#    copy: removed members, revoked invitations, rejected join requests, people and
#    projects deleted (in the app or by hand) and join requests deleted by hand. The restored database would otherwise let a removed
#    person back in. If something is left that only a person can do (a project or
#    records deleted by hand), or the re-applying fails, nothing is started and the
#    site stays closed until Burak has dealt with it and runs docker compose up -d.
set -euo pipefail
cd "$(dirname "$0")"
. ./lib.sh

old_tag="${1:?Usage: ./rollback.sh <previous-commit-sha> [--yes]}"
require_sha "$old_tag"
require_env_file
command -v openssl >/dev/null || fail "openssl is needed to make the new token key."
command -v sqlite3 >/dev/null || fail "sqlite3 is needed to re-apply removals. Install it once with: sudo apt install -y sqlite3"
for file in cleanup.sh delete-person.sql delete-project.sql; do
  [ -f "./$file" ] || fail "$file must sit next to rollback.sh (copy it from deploy/)."
done

current_tag="$(get_env IMAGE_TAG)"
[ -n "$current_tag" ] || fail "IMAGE_TAG is empty in .env."
require_sha "$current_tag"
[ "$current_tag" != "$old_tag" ] || fail "The server already runs $old_tag."

# update.sh named its copy after the build it installed, which is the build being
# rolled back from. Only that copy matches the database this build has been using.
echo "Looking for the database copy taken by the update to $current_tag..."
# Both SHAs were checked as full hex above, so they are safe inside a pattern.
backup="$(in_data 'ls -1t "/data/backups/pre-update-$1-from-"*.db 2>/dev/null | head -n 1 || true' "$current_tag")"
backup="$(printf "%s" "$backup" | tr -d "[:cntrl:]")"
[ -n "$backup" ] || fail "There is no database copy from the update to $current_tag. Nothing was changed."
echo "Copy: $backup"
case "$backup" in
  /data/backups/pre-update-"$current_tag"-from-"$old_tag"-*.db) ;;
  *) expected="${backup#/data/backups/pre-update-"$current_tag"-from-}"
     fail "The copy for $current_tag was taken before the update from ${expected%%-*}, not $old_tag. Run: ./rollback.sh ${expected%%-*}. Nothing was changed." ;;
esac
echo
echo "This will:"
echo "  - go back to build $old_tag"
echo "  - replace the database with that copy (later changes are kept aside, not deleted)"
echo "  - make every unused sign-in link stop working"
echo "  - sign everyone out"
echo "  - re-apply, before the app starts, what you removed after the copy: removed"
echo "    members, revoked invitations, rejected join requests and deleted people and"
echo "    projects (it asks for sudo). If something is left that you must do by hand, the"
echo "    app stays closed until you start it."
if [ "${2:-}" != "--yes" ]; then
  read -r -p "Type yes to continue: " answer
  [ "$answer" = "yes" ] || fail "Cancelled. Nothing was changed."
fi

echo "1/6 Stopping the API..."
docker compose stop api
# The old build, from now on: a later docker compose up -d can never start the bad build
# on the restored database.
set_env IMAGE_TAG "$old_tag"
# From here on, any failure leaves the whole app closed: the restored database may still
# let removed people in until the removals are re-applied.
close_on_failure() {
  local code=$?
  [ "$code" -eq 0 ] && return 0
  trap - EXIT
  docker compose stop web >&2 || true
  echo >&2
  echo "The rollback did not finish. The app stays CLOSED: the API is stopped and the web" >&2
  echo "server was stopped, because what you removed after the copy has not been" >&2
  echo "re-applied yet and a removed person could get back in." >&2
  exit "$code"
}
trap close_on_failure EXIT

echo "2/6 Restoring the database copy..."
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
in_data '
  set -e
  # Keep what is being replaced, in case it is needed to investigate.
  mv /data/idea-discovery.db "/data/backups/rolled-back-$2.db" 2>/dev/null || true
  if [ -f /data/idea-discovery.db-wal ]; then mv /data/idea-discovery.db-wal "/data/backups/rolled-back-$2.db-wal"; fi
  # mv keeps the old modification time, and the app deletes rolled-back copies by that
  # time. Without this, a database last written weeks ago would be deleted soon after
  # the restart.
  if [ -f "/data/backups/rolled-back-$2.db" ]; then touch "/data/backups/rolled-back-$2.db"; fi
  if [ -f "/data/backups/rolled-back-$2.db-wal" ]; then touch "/data/backups/rolled-back-$2.db-wal"; fi
  rm -f /data/idea-discovery.db-shm
  cp "$1" /data/idea-discovery.db
  if [ -f "$1-wal" ]; then cp "$1-wal" /data/idea-discovery.db-wal; fi
  echo "Restored $1"
  echo "The replaced database is kept as /data/backups/rolled-back-$2.db."
  # Keep only the newest two replaced databases.
  ls -1t /data/backups/rolled-back-*.db | tail -n +3 | while read -r old; do
    rm -f "$old" "$old-wal"
    echo "Deleted the older replaced database $old"
  done
' "$backup" "$stamp"

echo "3/6 Making every unused sign-in link stop working (new Auth__TokenKey)..."
set_env Auth__TokenKey "$(openssl rand -base64 48 | tr -d '\n')"

echo "4/6 Signing everyone out (deleting the Data Protection keys)..."
in_data 'rm -rf /data/keys && mkdir -m 700 /data/keys'

echo "5/6 Re-applying what was removed after the copy (the app is still stopped)..."
data_dir="$(get_env DATA_DIR)"
data_dir="${data_dir:-/srv/idea-discovery/data}"
replaced_db="$data_dir/backups/rolled-back-$stamp.db"
replay_status=0
# Run through bash, so a missing execute bit cannot stop it.
sudo bash ./cleanup.sh replay "$data_dir/idea-discovery.db" "$replaced_db" || replay_status=$?
if [ "$replay_status" -ne 0 ]; then
  echo >&2
  case "$replay_status" in
    3) echo "NOT STARTED. The removals were re-applied, but the entries listed above must be" >&2
       echo "done by hand first: follow docs/deployment.md ('Roll back', then the matching task" >&2
       echo "under 'Handling a privacy request'). The replaced database is $replaced_db." >&2 ;;
    4) echo "NOT STARTED. The removals were re-applied (committed), but the final VACUUM or" >&2
       echo "checkpoint failed, so old values may still be readable in the database file." >&2
       echo "Read the error above, fix the cause and run the same command again (it is safe" >&2
       echo "to repeat and lists what is left): sudo bash ./cleanup.sh replay \"$data_dir/idea-discovery.db\" \"$replaced_db\"" >&2 ;;
    *) echo "NOT STARTED. Re-applying the removals failed before it changed anything." >&2
       echo "1. Read the error above and fix its cause (a missing sqlite3, a wrong path, a full" >&2
       echo "   disk), then run again: sudo bash ./cleanup.sh replay \"$data_dir/idea-discovery.db\" \"$replaced_db\"" >&2
       echo "2. Only if that cannot work: start the app, list what was removed after the copy" >&2
       echo "   with the audit-log query in docs/deployment.md ('Roll back'), and repeat each in" >&2
       echo "   the app at once. Until that is done, a removed person who asks for a link could get in." >&2 ;;
  esac
  echo "The new token key is set and everyone is signed out. After the above, start the app with:" >&2
  echo "docker compose up -d" >&2
  exit 1
fi

trap - EXIT
echo "6/6 Starting build $old_tag..."
docker compose up -d
wait_healthy || fail "The API did not become healthy after the rollback."

echo
echo "Done. The server runs $old_tag with the database copy $backup."
echo "All sign-in links made before now are dead and everyone is signed out, and what you"
echo "removed after the copy was re-applied before the app started."
echo "Now ask people to request a new link; Burak can copy links on the People screen."
