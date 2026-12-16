import { createContext, useCallback, useContext, useEffect, useId, useRef, useState, type ReactNode, type RefObject } from 'react'
import { Link, NavLink, useLocation, useMatch } from 'react-router-dom'
import type { Room } from '../state/context'
import { hasDiscussion, roomPath, shownConversation } from '../state/roomRules'
import { useStore } from '../state/store'
import { fill, useT } from '../strings'
import { consultant as c } from '../strings/consultant'
import { useDemoT } from '../strings/demo'
import { Button } from './Button'
import { NoticeBox } from './Card'
import { Switch } from './Field'
import { Icon, type IconName } from './Icon'
import { LanguageSwitch } from './LanguageSwitch'
import { CountBadge, Pill } from './Pill'
import { useMenu } from './useMenu'
import styles from './AppShell.module.css'

// Only the first room after sign-in shows the hint. A reload or a return from the list
// should not bring it back. Keep the flag in memory, separate from the room's address.
export const BookmarkContext = createContext<RefObject<boolean> | null>(null)

// The idea and summary pages already read these points. Keep the header pill in sync
// with those reads instead of asking for a second, potentially stale copy.
export const RoomSummaryContext = createContext<((hasPoints: boolean) => void) | null>(null)

function BookmarkHelp({ to }: { to: string }) {
  const pending = useContext(BookmarkContext)
  const [visible, setVisible] = useState(() => pending?.current)
  const { t } = useT()
  useEffect(() => {
    if (pending) pending.current = false
  }, [pending])
  if (!visible) return null
  return (
    <aside className={styles.bookmark}>
      <Icon name="info" size={18} />
      <span>{t.auth.bookmark} <Link to={to}>{t.auth.projectLink}</Link></span>
      <Button variant="quiet" size="sm" iconOnly icon="close" onClick={() => setVisible(false)}>
        {t.auth.dismiss}
      </Button>
    </aside>
  )
}

interface NavItem {
  to: string
  icon: IconName
  label: string
  end?: boolean
  count?: number
  countLabel?: string
}

function NavList({ items, className }: { items: NavItem[]; className: string }) {
  return (
    <nav className={className}>
      {items.map((item) => (
        <NavLink
          key={item.to}
          to={item.to}
          end={item.end}
          className={({ isActive }) => (isActive ? styles.active : undefined)}
        >
          <Icon name={item.icon} />
          <span>{item.label}</span>
          {item.count !== undefined && <CountBadge count={item.count} label={item.countLabel ?? ''} />}
        </NavLink>
      ))}
    </nav>
  )
}

function ManageMenu({ items }: { items: NavItem[] }) {
  const { t } = useT()
  const { open, setOpen, root } = useMenu()
  const panelId = useId()
  return (
    <div
      className={styles.account}
      ref={root}
      onBlur={({ currentTarget, relatedTarget }) => {
        if (relatedTarget && !currentTarget.contains(relatedTarget)) setOpen(false)
      }}
    >
      <Button variant="quiet" iconRight="chevron" aria-expanded={open} aria-controls={open ? panelId : undefined} onClick={() => setOpen(!open)}>
        {t.nav.manage}
      </Button>
      {open && (
        <div className={styles.accountMenu} id={panelId}>
          <NavList items={items} className={styles.manageLinks} />
        </div>
      )}
    </div>
  )
}

function DemoNote() {
  const { preview } = useDemoT()
  return (
    <div className={styles.sideNote}>
      <strong>{preview.label}</strong>
      <p>{preview.explain}</p>
    </div>
  )
}

function SimulatedNote() {
  const { sample } = useDemoT()
  return <small>{sample.notifySimulated}</small>
}

// The one switch for the emails that say something is waiting. In the shell, so it is on every screen.
function EmailSwitch({ className }: { className: string }) {
  const { me, setEmailNotifications } = useStore()
  const { t } = useT()
  if (!me) return null
  return (
    <div className={className}>
      <label className={styles.notifyRow}>
        <span>{t.notifications.label}</span>
        <Switch checked={me.emailNotifications} onChange={setEmailNotifications} label={t.notifications.label} />
      </label>
      {/* The demo sends nothing, and must not look as if it did. */}
      {__DEMO__ && <SimulatedNote />}
    </div>
  )
}

// On phones, what the header has no room for.
function AccountMenu() {
  const { me, signOut } = useStore()
  const { t } = useT()
  const { open, setOpen, root } = useMenu()
  const panelId = useId()
  if (!me) return null
  const close = () => setOpen(false)
  return (
    <div className={styles.account} ref={root}>
      <Button variant="quiet" iconOnly icon="account" aria-expanded={open} aria-controls={open ? panelId : undefined} onClick={() => setOpen(!open)}>
        {t.auth.account}
      </Button>
      {open && (
        <div className={styles.accountMenu} id={panelId}>
          <p>{fill(t.auth.signedInAs, { name: me.displayName })}</p>
          <Link to={me.isConsultant ? '/' : '/projects'} onClick={close}>
            {t.nav.projects}
          </Link>
          <EmailSwitch className={styles.menuSwitch} />
          <Link to="/privacy" onClick={close}>
            {t.privacy.link}
          </Link>
          <Button variant="quiet" icon="signOut" onClick={() => void signOut()}>
            {t.auth.signOut}
          </Button>
        </div>
      )}
    </div>
  )
}

interface ShellProps {
  // Without a room, the shell shows the person's project list.
  room?: Room
  // How many drafts wait for Burak in this room.
  queueCount?: number
  // Shown above the page, which stays as it is underneath.
  alert?: ReactNode
  children: ReactNode
}

// Navy sidebar on desktop; compact header and bottom navigation on phones.
export function AppShell({ room, queueCount = 0, alert, children }: ShellProps) {
  const store = useStore()
  const { me, setLanguage, signOut, actionError } = store
  const { t, lang, englishOnly, pick } = useT()
  const location = useLocation()
  const { pathname } = location
  const isConsultant = me?.isConsultant === true
  const base = room ? roomPath(room.id) : ''

  const sections: NavItem[] = room
    ? [
        { to: base, icon: 'idea', label: t.nav.idea, end: true },
        ...(hasDiscussion(room)
          ? [{ to: `${base}/discussion`, icon: 'discussion' as const, label: t.nav.discussion }]
          : []),
        { to: `${base}/summary`, icon: 'summary', label: t.nav.summary },
      ]
    : [{ to: isConsultant ? '/' : '/projects', icon: 'rooms', label: t.nav.projects, end: true }]

  // Burak's own items. People and the project list follow his language setting; the queue and
  // private notes are English only, and the notes are the demo's until the API has them.
  const review: NavItem[] = isConsultant && room && hasDiscussion(room)
    ? [{ to: `${base}/queue`, icon: 'queue', label: c.nav.review, count: queueCount, countLabel: c.nav.waiting }]
    : []
  const consultantItems: NavItem[] = isConsultant && room
    ? [
        { to: `${base}/people`, icon: 'people', label: t.nav.people },
        { to: `${base}/edit`, icon: 'edit', label: c.projectForm.editTitle },
        { to: `${base}/idea-page`, icon: 'idea', label: c.nav.ideaPage },
        ...(hasDiscussion(room)
          ? [{ to: `${base}/activity`, icon: 'activity' as const, label: c.nav.activity }]
          : []),
        ...(__DEMO__ && hasDiscussion(room)
          ? [{ to: `${base}/notes`, icon: 'notes' as const, label: c.nav.notes }]
          : []),
        // Back to the list; on the list itself the sections already hold it.
        { to: '/', icon: 'rooms', label: t.nav.projects, end: true },
      ]
    : []

  const title = room ? pick(room.title).text : isConsultant ? c.projects.title : t.projects.title
  const conversation = room ? shownConversation(room.conversations) : undefined
  const conversationLine = conversation
    ? [
        fill(t.room.conversation, { number: String(conversation.number) }),
        ...(conversation.state === 'finished' ? [t.room.finished] : []),
      ].join(' · ')
    : null
  // The draft pill belongs to the room's three sections, not to Join or Burak's screens.
  const signedInAs = me ? fill(t.auth.signedInAs, { name: me.displayName }) : null
  const onIdea = useMatch('/projects/:projectId') !== null
  const onSection = onIdea || sections.some((section) => section.to === pathname.replace(/\/+$/, ''))

  const onDiscussion = !!useMatch('/projects/:projectId/discussion')
  const latest = useRef(store)
  latest.current = store
  const [read, setRead] = useState<{
    location: typeof location
    roomId: string
    userId: string
    hasPoints: boolean
  }>()
  const roomId = room?.id
  const userId = me?.id
  const hasPoints = read?.location === location && read.roomId === roomId && read.userId === userId && read.hasPoints
  const reportSummary = useCallback((hasPoints: boolean) => {
    if (roomId && userId) setRead({ location, roomId, userId, hasPoints })
  }, [location, roomId, userId])
  useEffect(() => {
    if (!roomId || !onDiscussion || !userId) return
    let current = true
    latest.current.loadSummary(roomId).then((rows) => {
      if (current) reportSummary(rows.length > 0)
    }, () => {})
    return () => {
      current = false
    }
  }, [roomId, onDiscussion, reportSummary, userId])

  return (
    <div className={styles.shell}>
      <aside className={styles.sidebar}>
        <div className={styles.brand}>
          <span className={styles.mark}>
            <Icon name="brand" size={22} />
          </span>
          <div>
            <strong>{t.app.name}</strong>
            <small>{t.app.tagline}</small>
          </div>
        </div>

        {room && (
          <div>
            <div className={styles.label}>{t.nav.project}</div>
            <div className={styles.project}>
              <span className={styles.projectIcon}>
                <Icon name="idea" />
              </span>
              <div>
                <strong>{title}</strong>
                {conversationLine && <small>{conversationLine}</small>}
              </div>
            </div>
            <NavList items={[...sections, ...review]} className={styles.nav} />
            {!isConsultant && (
              <NavList items={[{ to: '/projects', icon: 'rooms', label: t.nav.projects, end: true }]} className={styles.nav} />
            )}
          </div>
        )}

        {!room && <NavList items={sections} className={styles.nav} />}

        {isConsultant && consultantItems.length > 0 && (
          <div>
            <div className={styles.label}>{t.nav.manage}</div>
            <NavList items={consultantItems} className={styles.nav} />
          </div>
        )}

        <EmailSwitch className={styles.sideSwitch} />

        <Link to="/privacy" className={styles.sideLink}>
          {t.privacy.link}
        </Link>

        {__DEMO__ && <DemoNote />}
      </aside>

      <div className={styles.main}>
        <header className={styles.topbar}>
          <div className={styles.crumb}>
            <span className={styles.crumbPath}>{t.app.name} / </span>
            {/* On phones the rooms list shows the app's name here, as its own title follows. */}
            {!room && <span className={`${styles.crumbName} ${styles.phoneOnly}`}>{t.app.name}</span>}
            <span className={room ? styles.crumbName : `${styles.crumbName} ${styles.desktopOnly}`}>
              {title}
            </span>
          </div>
          <div className={styles.topRight}>
            {signedInAs && me && (
              <span className={styles.who} title={signedInAs}>
                <span className={styles.whoFull}>{signedInAs}</span>
                {/* Where the header is tight, only the name shows; screen readers keep the full line. */}
                <span className={styles.whoName} aria-hidden="true">
                  {me.displayName}
                </span>
              </span>
            )}
            {onSection && room && hasPoints && (
              <span className={styles.status}>
                <Pill tone="amber">{t.status.draft}</Pill>
              </span>
            )}
            {!englishOnly && (
              <LanguageSwitch
                value={lang}
                onChange={setLanguage}
                label={t.language.label}
              />
            )}
            <Button
              variant="quiet"
              size="sm"
              icon="signOut"
              className={styles.signOut}
              aria-label={t.auth.signOut}
              onClick={() => void signOut()}
            >
              {t.auth.signOut}
            </Button>
            <AccountMenu />
          </div>
        </header>

        {isConsultant && room && (
          <div className={styles.strip}>
            {review.length > 0 && <NavList items={review} className={styles.review} />}
            <ManageMenu key={location.key} items={consultantItems} />
          </div>
        )}

        {actionError && (
          <div className={styles.alert} role="alert">
            <NoticeBox tone="amber">{t.errors[actionError]}</NoticeBox>
          </div>
        )}

        {alert && <div className={styles.alert}>{alert}</div>}
        {room && !isConsultant && onSection && <BookmarkHelp key={pathname} to={base} />}

        <div className={styles.content}>
          <RoomSummaryContext.Provider value={reportSummary}>{children}</RoomSummaryContext.Provider>
        </div>

        {room && <NavList items={sections} className={styles.bottomNav} />}
      </div>
    </div>
  )
}

// A scrolling page with the standard padding and width.
export function Page({ children, narrow }: { children: ReactNode; narrow?: boolean }) {
  return (
    <main className={styles.page}>
      <div className={narrow ? styles.narrow : styles.inner}>{children}</div>
    </main>
  )
}

interface PageTitleProps {
  title: string
  sub?: string
  // Shown beside the title, for example how many items are waiting.
  count?: { value: number; label: string }
  aside?: ReactNode
}

export function PageTitle({ title, sub, count, aside }: PageTitleProps) {
  return (
    <div className={styles.pageTitle}>
      <div>
        <h1>
          {title}
          {count && <CountBadge count={count.value} label={count.label} />}
        </h1>
        {sub && <p>{sub}</p>}
      </div>
      {aside}
    </div>
  )
}
