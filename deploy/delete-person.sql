-- Deletes people's accounts. The statements are written once, here: deploy/cleanup.sh (delete-person, and replay
-- after a restore) and the API (Burak's "Delete account") both run this file, inside their own transaction.
-- It works on the temp table target (Id, WithMessages), which the caller has filled; the consultant is never put in it.
-- WithMessages = 1 also deletes the person's messages; otherwise the messages stay and the account row is blanked.
-- The caller records the deletion in the log (person_deleted_by_hand) and checks the foreign keys.
-- A migration that adds a table named here must add it to standin_sql in cleanup.sh.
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
-- Find former members' projects too, before their traces go. They need never have reacted,
-- and private notes must go even when the person's messages stay.
CREATE TEMP TABLE target_project AS
  SELECT ProjectId AS Id FROM ProjectMembers WHERE UserId IN (SELECT Id FROM target)
  UNION SELECT ProjectId FROM Invitations WHERE AcceptedUserId IN (SELECT Id FROM target)
  UNION SELECT ProjectId FROM JoinRequests WHERE UserId IN (SELECT Id FROM target)
  UNION SELECT p.Id FROM AuditEvents a JOIN Projects p ON p.Id = a.ProjectId COLLATE NOCASE
    JOIN target t ON a.Details = 'user:' || lower(t.Id) WHERE a.Action = 'member_removed'
  UNION SELECT c.ProjectId FROM Messages m JOIN Conversations c ON c.Id = m.ConversationId
    WHERE m.AuthorId IN (SELECT Id FROM target)
  UNION SELECT st.ProjectId FROM SummaryReactions r JOIN SummaryStatements st ON st.Id = r.StatementId
    WHERE r.UserId IN (SELECT Id FROM target)
  UNION SELECT st.ProjectId FROM SummaryStatementSpeakers s JOIN SummaryStatements st ON st.Id = s.StatementId
    WHERE s.UserId IN (SELECT Id FROM target);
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
-- A summary run being written now may have read what is deleted here (the API deletes while it runs): close it, so
-- its late answer is thrown away. The same projects and conversations as above.
UPDATE SummaryProposalRuns SET State = 'Closed' WHERE State = 'Drafting' AND (ProjectId IN (SELECT Id FROM target_project)
  OR ConversationId IN (SELECT ConversationId FROM Messages WHERE AuthorId IN (SELECT Id FROM target WHERE WithMessages = 1)));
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
