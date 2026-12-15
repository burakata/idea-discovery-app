import { Button } from '../components/Button'
import { Empty, NoticeBox } from '../components/Card'
import type { AiMode } from '../state/context'
import { firstQuestionAction } from '../state/draftRules'
import { useDrafts } from '../state/useDraftFeed'
import { useT } from '../strings'
import styles from './Discussion.module.css'

interface Props {
  consultant: boolean
  mode: AiMode | null
  busy: boolean
  queue: string
  request: (button: HTMLButtonElement) => void
}

// Guidance for an empty first discussion. Nothing here is posted on anyone's behalf.
export function FirstQuestion({ consultant, mode, busy, queue, request }: Props) {
  const { t } = useT()
  const feed = useDrafts()
  const d = t.discussion
  if (!consultant) return <NoticeBox title={d.firstPrompt}>{d.firstHint}</NoticeBox>

  const action = firstQuestionAction(mode, feed?.loaded && !feed.retrying ? feed.drafts : undefined)
  if (action === 'manual') return <Empty>{d.firstManual}</Empty>
  return (
    <Empty>
      <span className={styles.firstQuestion}>
        {action === 'review' ? d.firstPrivate : d.firstDraft}
        {action === 'review' ? (
          <Button to={queue}>{d.reviewFirst}</Button>
        ) : (
          <Button icon="assistant" disabled={busy} onClick={(event) => request(event.currentTarget)}>
            {d.draftFirst}
          </Button>
        )}
      </span>
    </Empty>
  )
}
