import { useState, type ReactNode } from 'react'
import { Page, PageTitle } from '../components/AppShell'
import { Button } from '../components/Button'
import { Empty } from '../components/Card'
import { Icon, type IconName } from '../components/Icon'
import { Pill } from '../components/Pill'
import type { SummaryGroup, SummaryStatement } from '../state/context'
import { fill, useT } from '../strings'
import { pendingChecks, reviewOrder } from './summaryRules'
import styles from './Summary.module.css'

interface Props {
  ownerId?: string
  // Null while the summary is being read for the first time.
  statements: SummaryStatement[] | null
  // The first read failed: nothing is claimed about what the summary holds.
  failed: boolean
  onRetry: () => void
  renderStatement: (statement: SummaryStatement) => ReactNode
  // Burak's add button or form, for the two groups he can add to.
  renderAdd?: (group: 'early' | 'open') => ReactNode
  notice?: ReactNode
  aside?: ReactNode
}

// Owners see only populated groups. The consultant still needs the empty groups to add points.
// What each card holds and does is the screen's (Summary.tsx).
export function SummaryView({ ownerId, statements, failed, onRetry, renderStatement, renderAdd, notice, aside }: Props) {
  const { t } = useT()

  const pending = ownerId && statements ? pendingChecks(statements, ownerId) : []
  const reviewing = ownerId && statements?.some((s) => s.group === 'early') && !failed
  const remaining = pending.length === 1 ? t.summary.reviewOne : fill(t.summary.reviewMany, { count: String(pending.length) })
  const sub = reviewing ? (pending.length ? remaining : t.summary.reviewDone) : t.summary.sub
  const none = statements !== null && statements.length === 0

  return (
    <Page>
      <PageTitle title={t.summary.title} sub={sub} aside={aside} />
      {notice}
      {failed ? (
        <div className={styles.none} role="alert">
          <Empty>{t.summary.loadError}</Empty>
          <Button size="sm" onClick={onRetry}>{t.summary.retry}</Button>
        </div>
      ) : statements === null && (
        <div className={styles.none}>
          <Empty>{t.summary.loading}</Empty>
        </div>
      )}
      {none && !failed && (
        <div className={styles.none}>
          <Empty>{ownerId ? t.summary.awaitingReview : t.summary.nothingShared}</Empty>
        </div>
      )}
      {statements !== null && (
        <SummaryGroups
          statements={statements}
          ownerId={ownerId}
          pending={pending}
          renderAdd={renderAdd}
          renderStatement={renderStatement}
        />
      )}
    </Page>
  )
}

type GroupProps = Pick<Props, 'ownerId' | 'renderAdd' | 'renderStatement'> & {
  statements: SummaryStatement[]
  pending: SummaryStatement[]
}

function SummaryGroups({ statements, ownerId, pending, renderAdd, renderStatement }: GroupProps) {
  const { t } = useT()
  const [onEntry] = useState(() => new Set(pending.map((s) => s.id)))
  // On phones the groups collapse. On desktop they stay open. Until a person opens or
  // closes one, a short group is open, so an owner does not miss it.
  const [toggled, setToggled] = useState<Partial<Record<SummaryGroup, boolean>>>({})
  const isOpen = (group: SummaryGroup, count: number) => toggled[group] ?? (group === 'early' || count <= 4)

  type Group = { key: SummaryGroup; icon: IconName; title: string; help: string }
  const confirmed: Group = { key: 'confirmed', icon: 'confirmed', title: t.summary.confirmed, help: t.summary.confirmedHelp }
  const early: Group = {
    key: 'early',
    icon: 'early',
    title: ownerId && pending.length ? t.summary.reviewTitle : t.summary.early,
    help: ownerId ? t.summary.reviewHelp : t.summary.earlyHelp,
  }
  const questions: Group = { key: 'open', icon: 'question', title: t.summary.open, help: t.summary.openHelp }
  const groups = ownerId ? [early, confirmed, questions] : [confirmed, early, questions]
  const none = statements.length === 0
  return (
    <div className={styles.groups} data-owner={ownerId ? true : undefined}>
      {groups.map((group) => {
        const rows = statements.filter((statement) => statement.group === group.key)
        if (ownerId && !rows.length) return null
        const inGroup = ownerId && group.key === 'early' ? reviewOrder(rows, onEntry) : rows
        const open = isOpen(group.key, inGroup.length)
        return (
          <section key={group.key} className={`${styles.group} ${styles[group.key]}`}>
            <h2 className={styles.heading}>
              <button
                type="button"
                className={styles.head}
                aria-expanded={open}
                onClick={() => setToggled({ ...toggled, [group.key]: !open })}
              >
                <span className={styles.icon}>
                  <Icon name={group.icon} />
                </span>
                <span className={styles.title}>{group.title}</span>
                {(!ownerId || group.key !== 'early') && <Pill tone="neutral">{inGroup.length}</Pill>}
                <span className={styles.chevron}>
                  <Icon name="chevron" />
                </span>
              </button>
            </h2>
            <div className={open ? styles.body : styles.bodyClosed}>
              <p className={styles.help}>{group.help}</p>
              {inGroup.length > 0 ? (
                <ul className={styles.items}>{inGroup.map(renderStatement)}</ul>
              ) : (
                !none && <Empty>{t.summary.empty}</Empty>
              )}
              {renderAdd && group.key !== 'confirmed' && <div className={styles.add}>{renderAdd(group.key)}</div>}
            </div>
          </section>
        )
      })}
    </div>
  )
}
