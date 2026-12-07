import { useState, type ReactNode } from 'react'
import { Page, PageTitle } from '../components/AppShell'
import { Button } from '../components/Button'
import { Empty } from '../components/Card'
import { Icon, type IconName } from '../components/Icon'
import { Pill } from '../components/Pill'
import type { SummaryGroup, SummaryStatement } from '../state/context'
import { useT } from '../strings'
import styles from './Summary.module.css'

interface Props {
  // Null while the summary is being read for the first time.
  statements: SummaryStatement[] | null
  // The first read failed: nothing is claimed about what the summary holds.
  failed: boolean
  onRetry: () => void
  renderStatement: (statement: SummaryStatement) => ReactNode
  // Burak's add button or form, for the two groups he can add to.
  renderAdd?: (group: 'early' | 'open') => ReactNode
  aside?: ReactNode
  // Anything between the title and the groups, such as a notice.
  children?: ReactNode
}

// The shared summary's layout, the same in both builds: three groups, each with its empty state.
// What each card holds and does is the screen's (Summary.tsx).
export function SummaryView({ statements, failed, onRetry, renderStatement, renderAdd, aside, children }: Props) {
  const { t } = useT()

  // On phones the groups collapse; on desktop all three are always open. Until a person opens or
  // closes one, a short group is open, so an owner does not miss it.
  const [toggled, setToggled] = useState<Partial<Record<SummaryGroup, boolean>>>({})
  const isOpen = (group: SummaryGroup, count: number) => toggled[group] ?? (group === 'early' || count <= 4)

  const groups: { key: SummaryGroup; icon: IconName; title: string; help: string }[] = [
    { key: 'confirmed', icon: 'confirmed', title: t.summary.confirmed, help: t.summary.confirmedHelp },
    { key: 'early', icon: 'early', title: t.summary.early, help: t.summary.earlyHelp },
    { key: 'open', icon: 'question', title: t.summary.open, help: t.summary.openHelp },
  ]

  const none = statements !== null && statements.length === 0

  return (
    <Page>
      <PageTitle title={t.summary.title} sub={t.summary.sub} aside={aside} />
      {children}
      {statements === null && (
        <div className={styles.none}>
          {failed ? (
            <div role="alert">
              <Empty>{t.summary.loadError}</Empty>
              <Button size="sm" onClick={onRetry}>
                {t.summary.retry}
              </Button>
            </div>
          ) : (
            <Empty>{t.summary.loading}</Empty>
          )}
        </div>
      )}
      {none && (
        <div className={styles.none}>
          <Empty>{t.summary.nothingShared}</Empty>
        </div>
      )}
      {statements !== null && (
        <div className={styles.groups}>
          {groups.map((group) => {
            const inGroup = statements.filter((statement) => statement.group === group.key)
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
                    <Pill tone="neutral">{inGroup.length}</Pill>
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
      )}
    </Page>
  )
}
