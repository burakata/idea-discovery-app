import { NoticeBox } from '../components/Card'
import { Pill } from '../components/Pill'
import type { AgentRun, ReviewerResult, SpecialistResult } from '../state/context'
import { fill } from '../strings'
import { consultant as c } from '../strings/consultant'
import styles from './Specialists.module.css'

const s = c.specialists

// What a finished run says, as plain text: a model wrote it, so nothing here is HTML or Markdown.
// The cited messages sit under the lines that cite them.
export function RunResult({ run }: { run: AgentRun }) {
  const { result } = run
  if (!result) return null
  return result.role === 'clarity_reviewer' ? (
    <Reviewer result={result} run={run} />
  ) : (
    <Specialist result={result} run={run} />
  )
}

function Reviewer({ result, run }: { result: ReviewerResult; run: AgentRun }) {
  const action = result.nextAction
  return (
    <div className={styles.result}>
      <p className={styles.finding}>{result.finding}</p>

      {result.evidence.length > 0 && (
        <div>
          <p className={styles.label}>{s.evidence}</p>
          <ul className={styles.evidence}>
            {result.evidence.map((line) => {
              const source = run.sources.find((entry) => entry.number === line.message)
              return (
                <li key={line.message}>
                  <p>
                    <strong>{fill(s.message, { number: String(line.message) })}</strong>
                    {source && ` · ${source.writer || c.activity.writers[source.role]}`}
                  </p>
                  <p>{line.point}</p>
                  {source && <blockquote className={styles.quote}>{source.text}</blockquote>}
                </li>
              )
            })}
          </ul>
        </div>
      )}

      {result.ambiguity && (
        <div>
          <div className={styles.pills}>
            <Pill tone="neutral">{s.ambiguity[result.ambiguity.kind]}</Pill>
          </div>
          <p>{result.ambiguity.text}</p>
        </div>
      )}

      {result.interviewerIssue && (
        <div>
          <p className={styles.label}>{s.interviewer}</p>
          <p>{result.interviewerIssue}</p>
        </div>
      )}

      <div>
        <div className={styles.pills}>
          <Pill tone="info">{s.nextAction[action.kind]}</Pill>
          <Pill tone="neutral">{s.nextAction[action.when]}</Pill>
        </div>
        {action.text && (
          <p className={styles.text} lang={action.language ?? undefined}>
            {action.text}
          </p>
        )}
      </div>

      <div>
        <p className={styles.label}>{s.why}</p>
        <p>{result.why}</p>
      </div>

      {result.caution && (
        <NoticeBox tone="amber" title={s.caution}>
          {result.caution}
        </NoticeBox>
      )}
    </div>
  )
}

function Specialist({ result, run }: { result: SpecialistResult; run: AgentRun }) {
  return (
    <div className={styles.result}>
      {run.purpose && (
        <div>
          <p className={styles.label}>{s.topic}</p>
          <p>{run.purpose}</p>
        </div>
      )}
      <div>
        <p className={styles.label}>{s.explanation}</p>
        <p className={styles.plain} lang={result.language}>
          {result.explanation}
        </p>
      </div>
      <div>
        <p className={styles.label}>{s.question}</p>
        <p className={styles.text} lang={result.language}>
          {result.question}
        </p>
      </div>
      <p className={styles.note}>{s.notChecked}</p>
    </div>
  )
}

