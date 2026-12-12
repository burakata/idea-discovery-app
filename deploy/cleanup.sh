#!/usr/bin/env bash
# Removes a person's data from the database by hand, and repeats removals after a restore.
# Run it with the sqlite3 command-line tool installed, on the database files you name,
# with the API stopped (the API must not write while it runs). Use sudo on the server.
#
# Usage (from this folder):
#   ./cleanup.sh delete-person <db> <person-id> [--with-messages]
#       Deletes one person's account (docs/deployment.md, "Delete one person's account").
#       Without --with-messages their messages stay and the account row is blanked.
#   ./cleanup.sh replay <restored-db> <replaced-db>
#       After a restore: repeats, on the restored database, what was done by hand and in
#       the app after the copy was made and is read from the replaced database: member
#       removals (unless the person was added again later), invitation revocations, join
#       rejections, join requests and people deleted by hand. Running it twice changes
#       nothing. It also removes invitations and join requests that exist only in the
#       restored database (deleted by hand since), revokes invitations accepted since by
#       someone who is no longer a member, and copies each project's join-link state.
#       It lists the entries it cannot repeat (a project or records deleted by
#       hand) and then exits with 3.
#
# Exit codes: 0 = done, nothing left to do. 3 = replay finished, but the listed entries
# must be done by hand. 1 = failed, nothing was changed. 2 = wrong call. 4 = the changes
# were committed, but the final VACUUM or checkpoint failed (see the message).
#
# All the SQL of one run is a single transaction. Any error stops it and nothing is
# changed. After the commit VACUUM and the checkpoint rewrite the file and empty its
# log, so deleted rows are not left readable in free pages or in the log.
set -euo pipefail

usage() {
  cat >&2 <<'USAGE'
Usage:
  ./cleanup.sh delete-person <db> <person-id> [--with-messages]
  ./cleanup.sh replay <restored-db> <replaced-db>
USAGE
  exit 2
}

fail() { echo "ERROR: $*" >&2; exit 1; }

# A database path goes into ATTACH '...', so it must exist and hold no single quote.
check_db() {
  case "$1" in
    *"'"*) fail "The path '$1' contains a single quote." ;;
    -*) fail "The path '$1' starts with a dash." ;;
  esac
  [ -f "$1" ] || fail "There is no database file at '$1'."
}

# After a run under sudo, a -wal or -shm file SQLite made must belong to whoever owns
# the database, or the API cannot open it. Absent files are fine.
give_back_ownership() {
  local db="$1" extra
  for extra in "$db-wal" "$db-shm"; do
    chown --reference="$db" "$extra" 2>/dev/null || true
  done
}

# run_sql DB: runs the SQL on stdin with sqlite3. The SQL prints a marker line right
# after COMMIT, so a failure afterwards (VACUUM, checkpoint) can be told from one before
# it. Returns 0 = done, 1 = failed before the commit (nothing changed), 4 = committed,
# but the VACUUM or checkpoint failed.
run_sql() {
  local out status=0 committed=1
  out="$(mktemp)"
  sqlite3 "$1" > "$out" || status=$?
  grep -vx 'CLEANUP-COMMITTED' "$out" || true
  grep -qx 'CLEANUP-COMMITTED' "$out" || committed=0
  rm -f "$out"
  [ "$status" -eq 0 ] && return 0
  [ "$committed" -eq 1 ] && return 4
  return 1
}

# Tell the truth about a failed run (status from run_sql) and stop.
report_run() {
  case "$1" in
    0) return 0 ;;
    4) echo "ERROR: The changes were COMMITTED, but the final VACUUM or checkpoint failed, so old" >&2
       echo "values may still be readable in the file's free pages or log. Fix the cause (disk" >&2
       echo "space? the file busy?), then run this command again: it is safe to repeat, changes" >&2
       echo "nothing it already did, and lists what is still left to do by hand." >&2
       exit 4 ;;
    *) fail "The run failed before it changed anything: the database is as it was." ;;
  esac
}

# Databases from before a migration lack some tables. The person statements name them, so
# for each one that is missing in DB, print a temp stand-in with the columns they use.
# Only when missing: a temp table of the same name would hide a real one.
standin_sql() {
  local name columns
  while IFS='|' read -r name columns; do
    [ "$(sqlite3 -readonly "$1" "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '$name';" </dev/null)" = 0 ] || continue
    echo "CREATE TEMP TABLE $name ($columns);"
  # A migration that adds a table person_sql touches must add it to this list.
  done <<'TABLES'
SummaryReactions|Id TEXT, UserId TEXT, StatementId TEXT
SummaryStatements|Id TEXT, ProjectId TEXT
SummaryCorrectionTranslations|ReactionId TEXT
SummaryStatementSpeakers|UserId TEXT
MessageTranslations|MessageId TEXT
LeadDrafts|State TEXT, ConversationId TEXT, AgentRunId TEXT, Text TEXT, OriginalText TEXT, AnswersMessageId TEXT, RequestedById TEXT, DecidedById TEXT
SummaryProposalRuns|Id TEXT, ProjectId TEXT, ConversationId TEXT, RequestedById TEXT
SummaryProposals|Id TEXT, RunId TEXT, ProjectId TEXT, State TEXT, TextEn TEXT, TextTr TEXT, OriginalTextEn TEXT, OriginalTextTr TEXT, DecidedById TEXT
SummaryProposalSources|ProposalId TEXT, MessageId TEXT
SummaryStatementSources|MessageId TEXT
AgentRuns|Id TEXT, ProjectId TEXT, ConversationId TEXT, RequestedById TEXT
AgentRunSources|RunId TEXT, MessageId TEXT
ProjectInstructionVersions|CreatedById TEXT
OutputVersions|ProjectId TEXT, ConversationId TEXT, State TEXT, CreatedById TEXT, DecidedById TEXT
TABLES
}

# The person-deletion statements, written once. They work on the temp table
# target (Id, WithMessages), which the caller has filled. WithMessages = 1 also deletes
# the person's messages; otherwise the messages stay and the account row is blanked.
person_sql() {
  cat <<'SQL'
CREATE TEMP TABLE target_email (Email TEXT);
INSERT INTO target_email SELECT Email FROM Users WHERE Id IN (SELECT Id FROM target) AND Email IS NOT NULL;
CREATE TEMP TABLE target_invitation (Id TEXT);
INSERT INTO target_invitation SELECT Id FROM Invitations
  WHERE AcceptedUserId IN (SELECT Id FROM target) OR Email IN (SELECT Email FROM target_email) COLLATE NOCASE;
CREATE TEMP TABLE target_request (Id TEXT);
INSERT INTO target_request SELECT Id FROM JoinRequests WHERE UserId IN (SELECT Id FROM target);
-- Drafts never published may quote the person: remove them in every conversation the person wrote in.
DELETE FROM LeadDrafts WHERE State <> 'Approved' AND ConversationId IN
  (SELECT ConversationId FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1));
-- An approved draft keeps the model's unedited text, which may quote the person: set it to the published text.
UPDATE LeadDrafts SET OriginalText = Text WHERE State = 'Approved' AND ConversationId IN
  (SELECT ConversationId FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1));
DELETE FROM LeadDrafts WHERE AnswersMessageId IN
  (SELECT Id FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1));
-- The person's projects, found before the reactions go: where they are a member, and where they reacted
-- (a removed member keeps their reactions, so those still lead to the project).
CREATE TEMP TABLE target_project (Id TEXT, WithMessages INTEGER);
INSERT INTO target_project SELECT pm.ProjectId, t.WithMessages FROM ProjectMembers pm JOIN target t ON t.Id = pm.UserId;
INSERT INTO target_project SELECT st.ProjectId, t.WithMessages FROM SummaryReactions r
  JOIN SummaryStatements st ON st.Id = r.StatementId JOIN target t ON t.Id = r.UserId;
DELETE FROM SummaryCorrectionTranslations WHERE ReactionId IN (SELECT Id FROM SummaryReactions WHERE UserId IN (SELECT Id FROM target));
DELETE FROM SummaryReactions WHERE UserId IN (SELECT Id FROM target);
DELETE FROM SummaryStatementSpeakers WHERE UserId IN (SELECT Id FROM target);
UPDATE LeadDrafts SET RequestedById = NULL WHERE RequestedById IN (SELECT Id FROM target);
UPDATE LeadDrafts SET DecidedById = NULL WHERE DecidedById IN (SELECT Id FROM target);
UPDATE SummaryProposalRuns SET RequestedById = NULL WHERE RequestedById IN (SELECT Id FROM target);
UPDATE AgentRuns SET RequestedById = NULL WHERE RequestedById IN (SELECT Id FROM target);
UPDATE SummaryProposals SET DecidedById = NULL WHERE DecidedById IN (SELECT Id FROM target);
UPDATE ProjectInstructionVersions SET CreatedById = NULL WHERE CreatedById IN (SELECT Id FROM target);
UPDATE OutputVersions SET CreatedById = NULL WHERE CreatedById IN (SELECT Id FROM target);
UPDATE OutputVersions SET DecidedById = NULL WHERE DecidedById IN (SELECT Id FROM target);
-- Summary suggestions (Burak-only, short-lived) may quote or restate the person. One not approved goes: when the
-- messages are deleted, any in a conversation the person wrote in or resting on their messages; always, any in a
-- project the person is or was a member of, or reacted in. An approved one keeps the wording Burak approved, and its original
-- is set to that. Then the links to the deleted messages go.
CREATE TEMP TABLE target_proposal (Id TEXT);
INSERT INTO target_proposal SELECT ProposalId FROM SummaryProposalSources WHERE MessageId IN
  (SELECT Id FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1));
INSERT INTO target_proposal SELECT p.Id FROM SummaryProposals p JOIN SummaryProposalRuns r ON r.Id = p.RunId
  WHERE r.ConversationId IN
    (SELECT ConversationId FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1));
INSERT INTO target_proposal SELECT Id FROM SummaryProposals WHERE ProjectId IN (SELECT Id FROM target_project);
UPDATE SummaryProposals SET OriginalTextEn = TextEn, OriginalTextTr = TextTr
  WHERE State = 'Approved' AND Id IN (SELECT Id FROM target_proposal);
DELETE FROM SummaryProposalSources WHERE ProposalId IN
  (SELECT Id FROM SummaryProposals WHERE State <> 'Approved' AND Id IN (SELECT Id FROM target_proposal));
DELETE FROM SummaryProposals WHERE State <> 'Approved' AND Id IN (SELECT Id FROM target_proposal);
DELETE FROM SummaryProposalSources WHERE MessageId IN
  (SELECT Id FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1));
-- Specialist runs (Burak-only) may quote or restate the person: always, every run in a project the person is or was
-- a member of, or reacted in, goes, with its sources; when the messages are deleted, also every run in a conversation
-- the person wrote in.
-- A draft made from such a run (Send to my queue) holds the run's text: one not approved goes with it. (In a
-- conversation the person wrote in, the drafts already went above.)
-- LeadDrafts.ConsultRunId (the run the Lead asked for itself) needs nothing here: it is not a foreign key,
-- and an id left pointing at a deleted run is harmless (Burak's queue then shows no run behind it).
DELETE FROM LeadDrafts WHERE State <> 'Approved' AND AgentRunId IN
  (SELECT Id FROM AgentRuns WHERE ProjectId IN (SELECT Id FROM target_project));
DELETE FROM AgentRunSources WHERE RunId IN (SELECT Id FROM AgentRuns WHERE ProjectId IN (SELECT Id FROM target_project));
DELETE FROM AgentRuns WHERE ProjectId IN (SELECT Id FROM target_project);
DELETE FROM AgentRunSources WHERE RunId IN (SELECT Id FROM AgentRuns WHERE ConversationId IN
  (SELECT ConversationId FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1)));
DELETE FROM AgentRunSources WHERE MessageId IN
  (SELECT Id FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1));
DELETE FROM AgentRuns WHERE ConversationId IN
  (SELECT ConversationId FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1));
-- A draft of the idea snapshot or the next-conversation guide that was never approved (the Summary Editor's, waiting
-- or rejected) may quote the person too: always in their projects, and in the conversations they wrote in.
DELETE FROM OutputVersions WHERE State <> 'Approved' AND ProjectId IN (SELECT Id FROM target_project);
DELETE FROM OutputVersions WHERE State <> 'Approved' AND ConversationId IN
  (SELECT ConversationId FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1));
DELETE FROM SummaryStatementSources WHERE MessageId IN
  (SELECT Id FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1));
DELETE FROM MessageTranslations WHERE MessageId IN
  (SELECT Id FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1));
-- An answer to a multiple-choice question is one of these messages: its link to the option goes with it.
-- Questions and their options belong to the assistant's messages, so a person's removal leaves them.
DELETE FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1);
DELETE FROM SignInTokens WHERE UserId IN (SELECT Id FROM target);
DELETE FROM SignInTokens WHERE InvitationId IN (SELECT Id FROM target_invitation);
UPDATE AuditEvents SET Details = substr(Details, 1, instr(Details, ' to:') - 1)
  WHERE instr(Details, ' to:') > 0
    AND (EXISTS (SELECT 1 FROM target t WHERE AuditEvents.Details LIKE 'user:' || lower(t.Id) || ' to:%')
      OR EXISTS (SELECT 1 FROM target_invitation i WHERE AuditEvents.Details LIKE 'invitation:' || lower(i.Id) || ' to:%'));
DELETE FROM AuditEvents WHERE ActorUserId IN (SELECT Id FROM target)
  OR EXISTS (SELECT 1 FROM target_request r WHERE AuditEvents.Details LIKE 'request:' || lower(r.Id) || '%');
DELETE FROM Invitations WHERE Id IN (SELECT Id FROM target_invitation);
DELETE FROM JoinRequests WHERE Id IN (SELECT Id FROM target_request);
DELETE FROM UserSessions WHERE UserId IN (SELECT Id FROM target);
DELETE FROM ProjectMembers WHERE UserId IN (SELECT Id FROM target);
DELETE FROM Users WHERE Id IN (SELECT Id FROM target)
  AND NOT EXISTS (SELECT 1 FROM Messages m WHERE m.AuthorId = Users.Id);
UPDATE Users SET Email = NULL, DisplayName = '', UiLanguage = 'en' WHERE Id IN (SELECT Id FROM target);
SQL
}

# The end of every run: the database must have no broken reference. The temp table makes
# a problem an error (an error stops the script), because the pragma alone only prints.
check_sql() {
  cat <<'SQL'
CREATE TEMP TABLE fk_ok (n INTEGER CHECK (n = 0));
INSERT INTO fk_ok SELECT COUNT(*) FROM pragma_foreign_key_check;
PRAGMA foreign_key_check;
SQL
}

cmd_delete_person() {
  [ $# -ge 2 ] && [ $# -le 3 ] || usage
  local db="$1" person="$2" with=0
  if [ $# -eq 3 ]; then
    [ "$3" = "--with-messages" ] || usage
    with=1
  fi
  [[ "$person" =~ ^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$ ]] \
    || fail "'$person' is not a person id (36 characters: hex digits and dashes)."
  check_db "$db"

  local messages=kept
  [ "$with" = 1 ] && messages=deleted

  local status=0
  {
    echo ".bail on"
    echo "PRAGMA foreign_keys = ON;"
    standin_sql "$db"
    echo "BEGIN IMMEDIATE;"
    echo "CREATE TEMP TABLE target (Id TEXT, WithMessages INTEGER);"
    echo "INSERT INTO target SELECT Id, $with FROM Users WHERE Id = '$person' COLLATE NOCASE AND IsConsultant = 0;"
    # Stops the script unless exactly one account matches (never the consultant).
    echo "CREATE TEMP TABLE one_person (n INTEGER CHECK (n = 1));"
    echo "INSERT INTO one_person SELECT COUNT(*) FROM target;"
    person_sql
    echo "INSERT INTO AuditEvents (Id, Action, ActorUserId, ProjectId, Details, IpAddress, CreatedAt)"
    echo "  SELECT lower(hex(randomblob(16))), 'person_deleted_by_hand', NULL, NULL, 'user:' || lower(Id) || ' messages:$messages', NULL, strftime('%Y-%m-%d %H:%M:%f', 'now') FROM target;"
    check_sql
    echo "COMMIT;"
    echo ".print CLEANUP-COMMITTED"
    echo "VACUUM;"
    echo "PRAGMA wal_checkpoint(TRUNCATE);"
  } | run_sql "$db" || status=$?
  give_back_ownership "$db"
  report_run "$status"
}

# How many of the two join-link columns the Projects table of a database has.
join_columns() {
  sqlite3 -readonly "$1" "SELECT COUNT(*) FROM pragma_table_info('Projects') WHERE name IN ('AskToJoinEnabled', 'JoinCode');"
}

cmd_replay() {
  [ $# -eq 2 ] || usage
  local restored="$1" replaced="$2"
  check_db "$restored"
  check_db "$replaced"
  [ "$restored" -ef "$replaced" ] && fail "The restored and the replaced database are the same file."

  # What the replaced database logged after the copy and this script cannot repeat.
  local pending
  pending="$(sqlite3 -readonly "$restored" "
ATTACH DATABASE '$replaced' AS old;
SELECT a.CreatedAt || '  ' || a.Action || '  ' || COALESCE(a.Details, '') FROM old.AuditEvents a
  WHERE a.Action IN ('project_deleted_by_hand', 'records_deleted_by_hand')
    AND lower(a.Id) NOT IN (SELECT lower(Id) FROM main.AuditEvents)
  ORDER BY a.CreatedAt;")" || { give_back_ownership "$restored"; give_back_ownership "$replaced"; fail "Could not read the logs. Nothing was changed."; }

  # Read before the pipeline, so a failure stops here instead of silently skipping the copy.
  local join_restored join_replaced
  join_restored="$(join_columns "$restored")" && [ -n "$join_restored" ] || fail "Could not read the Projects table of '$restored'. Nothing was changed."
  join_replaced="$(join_columns "$replaced")" && [ -n "$join_replaced" ] || fail "Could not read the Projects table of '$replaced'. Nothing was changed."

  local status=0
  {
    echo ".bail on"
    echo "PRAGMA foreign_keys = ON;"
    echo "ATTACH DATABASE '$replaced' AS old;"
    standin_sql "$restored"
    echo "BEGIN IMMEDIATE;"
    cat <<'SQL'
-- A member removal is repeated only if the person was not added to that project again later.
DELETE FROM ProjectMembers WHERE EXISTS
  (SELECT 1 FROM old.AuditEvents a WHERE a.Action = 'member_removed'
     AND lower(a.ProjectId) = lower(ProjectMembers.ProjectId) AND a.Details = 'user:' || lower(ProjectMembers.UserId)
     AND NOT EXISTS (SELECT 1 FROM old.ProjectMembers o WHERE o.ProjectId = ProjectMembers.ProjectId
       AND o.UserId = ProjectMembers.UserId AND julianday(o.JoinedAt) > julianday(a.CreatedAt)));
UPDATE Invitations SET RevokedAt = (SELECT o.RevokedAt FROM old.Invitations o WHERE o.Id = Invitations.Id)
  WHERE RevokedAt IS NULL AND AcceptedAt IS NULL AND Id IN (SELECT Id FROM old.Invitations WHERE RevokedAt IS NOT NULL);
UPDATE JoinRequests SET State = 'Rejected',
    DecidedAt = (SELECT o.DecidedAt FROM old.JoinRequests o WHERE o.Id = JoinRequests.Id),
    DecidedById = (SELECT o.DecidedById FROM old.JoinRequests o WHERE o.Id = JoinRequests.Id)
  WHERE State = 'Pending' AND Id IN (SELECT Id FROM old.JoinRequests WHERE State = 'Rejected');
-- The app never deletes an invitation or a join request; only a deletion by hand does. So
-- one that the replaced database no longer has was deleted by hand after the copy (for
-- example the invitation of someone who accepted it later and was then deleted).
CREATE TEMP TABLE gone_invitation (Id TEXT);
INSERT INTO gone_invitation SELECT Id FROM Invitations WHERE lower(Id) NOT IN (SELECT lower(Id) FROM old.Invitations);
DELETE FROM SignInTokens WHERE InvitationId IN (SELECT Id FROM gone_invitation);
UPDATE AuditEvents SET Details = substr(Details, 1, instr(Details, ' to:') - 1)
  WHERE instr(Details, ' to:') > 0
    AND EXISTS (SELECT 1 FROM gone_invitation i WHERE AuditEvents.Details LIKE 'invitation:' || lower(i.Id) || ' to:%');
DELETE FROM Invitations WHERE Id IN (SELECT Id FROM gone_invitation);
CREATE TEMP TABLE gone_request (Id TEXT);
INSERT INTO gone_request SELECT Id FROM JoinRequests WHERE lower(Id) NOT IN (SELECT lower(Id) FROM old.JoinRequests);
DELETE FROM AuditEvents WHERE EXISTS (SELECT 1 FROM gone_request g WHERE AuditEvents.Details LIKE 'request:' || lower(g.Id) || '%');
DELETE FROM JoinRequests WHERE Id IN (SELECT Id FROM gone_request);
-- A pending invitation that was accepted after the copy by someone who is no longer a member
-- must not stay open (it holds their name and address, and would let them in again).
UPDATE Invitations SET RevokedAt = COALESCE((SELECT o.RevokedAt FROM old.Invitations o WHERE o.Id = Invitations.Id), strftime('%Y-%m-%d %H:%M:%f', 'now'))
  WHERE RevokedAt IS NULL AND AcceptedAt IS NULL AND Id IN
    (SELECT o.Id FROM old.Invitations o WHERE o.AcceptedUserId IS NOT NULL AND NOT EXISTS
      (SELECT 1 FROM old.ProjectMembers m WHERE m.ProjectId = o.ProjectId AND m.UserId = o.AcceptedUserId));
-- People deleted by hand: the same statements as delete-person, driven by the log.
CREATE TEMP TABLE target (Id TEXT, WithMessages INTEGER);
INSERT INTO target SELECT u.Id, a.Details LIKE '% messages:deleted' FROM old.AuditEvents a
  JOIN Users u ON lower(u.Id) = substr(a.Details, 6, 36)
  WHERE a.Action = 'person_deleted_by_hand' AND a.Details LIKE 'user:%' AND u.IsConsultant = 0;
SQL
    person_sql
    cat <<'SQL'
-- Keep the record that these deletions were made.
INSERT INTO AuditEvents (Id, Action, ActorUserId, ProjectId, Details, IpAddress, CreatedAt)
  SELECT Id, Action, ActorUserId, ProjectId, Details, IpAddress, CreatedAt FROM old.AuditEvents
  WHERE Action IN ('person_deleted_by_hand', 'join_request_deleted_by_hand') AND Id NOT IN (SELECT Id FROM AuditEvents);
SQL
    # The join link: a link turned off or renewed after the copy must stay so, or an old or
    # leaked code works again. Only when both databases have the two columns.
    if [ "$join_restored" = 2 ] && [ "$join_replaced" = 2 ]; then
      cat <<'SQL'
UPDATE Projects SET
    AskToJoinEnabled = (SELECT o.AskToJoinEnabled FROM old.Projects o WHERE o.Id = Projects.Id),
    JoinCode = (SELECT o.JoinCode FROM old.Projects o WHERE o.Id = Projects.Id)
  WHERE Id IN (SELECT Id FROM old.Projects);
SQL
    fi
    check_sql
    echo "COMMIT;"
    echo ".print CLEANUP-COMMITTED"
    echo "DETACH DATABASE old;"
    echo "VACUUM;"
    echo "PRAGMA wal_checkpoint(TRUNCATE);"
  } | run_sql "$restored" || status=$?
  give_back_ownership "$restored"
  give_back_ownership "$replaced"
  # Shown in every outcome, also when the run failed or the final VACUUM did.
  if [ -n "$pending" ]; then
    echo "These entries of the replaced database are NOT repeated by this script;"
    echo "do them by hand (docs/deployment.md):"
    echo "$pending"
  fi
  report_run "$status"
  if [ -n "$pending" ]; then exit 3; fi
  echo "Repeated everything. Nothing is left to do by hand."
}

[ $# -ge 1 ] || usage
command -v sqlite3 >/dev/null || fail "sqlite3 is needed. Install it once with: sudo apt install -y sqlite3"
command="$1"
shift
case "$command" in
  delete-person) cmd_delete_person "$@" ;;
  replay) cmd_replay "$@" ;;
  *) usage ;;
esac
