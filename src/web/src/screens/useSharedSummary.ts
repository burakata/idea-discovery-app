import { useCallback, useContext, useEffect, useRef, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { ApiError } from '../api/client'
import { RoomSummaryContext } from '../components/AppShell'
import type { IdeaPageContent, SummaryStatement } from '../state/context'
import { useStore } from '../state/store'
import { useT } from '../strings'
import { watchPublished } from './publishedRefresh'
import { correctionReadDelay } from './summaryRules'

// Each screen remounts for a new viewer or project. Only the owner's idea and
// summary watch for new publications. Print and the consultant still just check
// for pending translations, and the demo reads its local store on navigation.
export function useSharedSummary(projectId: string, page: 'summary' | 'idea' | 'print' = 'print', paused = false) {
  const store = useStore()
  const latest = useRef(store)
  latest.current = store
  const { lang } = useT()
  const navigate = useNavigate()
  const reportSummary = useContext(RoomSummaryContext)
  const live = page !== 'print' && store.me?.isConsultant === false
  const [statements, setStatements] = useState<SummaryStatement[] | null>(null)
  const [content, setContent] = useState<IdeaPageContent | null>()
  const [failed, setFailed] = useState(false)
  const newest = useRef(0)
  const [loaded, setLoaded] = useState(0)
  const hasPoints = !!statements?.length

  useEffect(() => {
    if (page !== 'print') reportSummary?.(hasPoints)
  }, [hasPoints, page, reportSummary])

  const read = useCallback(async (current: () => boolean, background: boolean) => {
    let rows: SummaryStatement[] | undefined
    try {
      rows = await latest.current.loadSummary(projectId)
      if (!current()) return
      // Read even when the summary is unchanged. A snapshot can be published separately.
      const idea = page === 'idea' ? await latest.current.loadIdea(projectId, rows) : undefined
      if (!current()) return
      setStatements(rows)
      setContent(idea)
      setFailed(false)
      return rows
    } catch (error) {
      if (!current()) return
      if (live && error instanceof ApiError && error.status === 404) {
        navigate('/projects', { replace: true })
        return
      }
      // Keep the last good page after a transient background failure.
      if (!background) {
        if (rows) setStatements(rows)
        setContent(null)
        setFailed(true)
      }
    }
  }, [projectId, page, live, navigate])

  const reload = useCallback(async () => {
    const mine = ++newest.current
    const rows = await read(() => mine === newest.current, false)
    if (mine === newest.current) setLoaded(mine)
    return rows
  }, [read])

  useEffect(() => {
    void reload()
    return () => { newest.current++ }
  }, [reload, store.languageSaves])

  useEffect(() => {
    if (__DEMO__ || paused || !loaded || loaded !== newest.current) return
    let current = true
    const ready = () => current && loaded === newest.current
    let rows = statements
    let attempt = 0
    const delay = () => page === 'idea' || !rows ? null : correctionReadDelay(rows, lang, attempt)
    if (!live && delay() === null) return
    const stop = watchPublished(async () => {
      if (!ready()) return
      if (rows && correctionReadDelay(rows, lang, 0) !== null) attempt++
      else attempt = 0
      rows = await read(ready, true) ?? rows
    }, delay, live)
    return () => {
      current = false
      stop()
    }
    // A successful background read updates rows above. Only a foreground reload
    // or an edit starts a new watch, so translation backoff survives re-renders.
  }, [loaded, read, live, page, lang, paused])

  return { statements, content, failed, reload }
}
