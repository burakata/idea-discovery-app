-- Deletes projects with everything in them. The statements are written once, here: deploy/cleanup.sh (replay after a
-- restore) and the API (Burak's "Delete project") both run this file, inside their own transaction.
-- It works on the temp table doomed_project (Id), which the caller has filled. The people stay: their accounts,
-- sessions and own sign-in links are not part of a project. TranslationSpends hold only counts, times and ids.
-- The caller records the deletion in the log (project_deleted) and checks the foreign keys.
-- A migration that adds a table with project data must add it here and to standin_sql in cleanup.sh.
DELETE FROM LeadDrafts WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM SummaryProposalSources WHERE ProposalId IN (SELECT Id FROM SummaryProposals WHERE ProjectId IN (SELECT Id FROM doomed_project));
DELETE FROM SummaryStatementSources WHERE StatementId IN (SELECT Id FROM SummaryStatements WHERE ProjectId IN (SELECT Id FROM doomed_project));
DELETE FROM SummaryProposals WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM SummaryProposalRuns WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM AgentRunSources WHERE RunId IN (SELECT Id FROM AgentRuns WHERE ProjectId IN (SELECT Id FROM doomed_project));
DELETE FROM AgentRuns WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM SummaryCorrectionTranslations WHERE ReactionId IN
  (SELECT r.Id FROM SummaryReactions r JOIN SummaryStatements st ON st.Id = r.StatementId WHERE st.ProjectId IN (SELECT Id FROM doomed_project));
DELETE FROM SummaryReactions WHERE StatementId IN (SELECT Id FROM SummaryStatements WHERE ProjectId IN (SELECT Id FROM doomed_project));
DELETE FROM SummaryStatementSpeakers WHERE StatementId IN (SELECT Id FROM SummaryStatements WHERE ProjectId IN (SELECT Id FROM doomed_project));
DELETE FROM SummaryStatementVersions WHERE StatementId IN (SELECT Id FROM SummaryStatements WHERE ProjectId IN (SELECT Id FROM doomed_project));
DELETE FROM SummaryStatements WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM OutputVersions WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM MessageTranslations WHERE MessageId IN
  (SELECT m.Id FROM Messages m JOIN Conversations c ON c.Id = m.ConversationId WHERE c.ProjectId IN (SELECT Id FROM doomed_project));
-- Questions point at their messages and answers point at their options: unlink, then options, then questions.
UPDATE Messages SET AnswersOptionId = NULL WHERE ConversationId IN (SELECT Id FROM Conversations WHERE ProjectId IN (SELECT Id FROM doomed_project)); -- needs:Messages.AnswersOptionId
DELETE FROM QuestionOptions WHERE QuestionId IN (SELECT Id FROM Questions WHERE ProjectId IN (SELECT Id FROM doomed_project));
DELETE FROM Questions WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM Messages WHERE ConversationId IN (SELECT Id FROM Conversations WHERE ProjectId IN (SELECT Id FROM doomed_project));
DELETE FROM Conversations WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM SignInTokens WHERE InvitationId IN (SELECT Id FROM Invitations WHERE ProjectId IN (SELECT Id FROM doomed_project));
DELETE FROM Invitations WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM JoinRequests WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM ProjectMembers WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM ProjectImages WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM ProjectInstructionVersions WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM AuditEvents WHERE ProjectId IN (SELECT Id FROM doomed_project);
DELETE FROM Projects WHERE Id IN (SELECT Id FROM doomed_project);
