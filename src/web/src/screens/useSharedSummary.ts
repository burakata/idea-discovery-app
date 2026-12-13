import { useCallback, useEffect, useRef, useState } from 'react'
import type { SummaryStatement } from '../state/context'
import { browserVisibility } from '../state/conversationFeed'
import { useStore } from '../state/store'
import { useT } from '../strings'
import { correctionReadDelay } from './summaryRules'

// Summary and Print receive corrections in the reader's saved language. A language change
// must trigger a fresh read after the server has saved it, even if nothing was pending before.
export function useSharedSummary(projectId: string, paused = false) {
  const { loadSummary, languageSaves } = useStore()
  const { lang } = useT()
  const latest = useRef(loadSummary)
  latest.current = loadSummary
  const [statements, setStatements] = useState<SummaryStatement[] | null>(null)
  const [failed, setFailed] = useState(false)
  const [attempt, setAttempt] = useState(0)
  const newest = useRef(0)

  const reload = useCallback(async () => {
    const mine = ++newest.current
    try {
      const rows = await latest.current(projectId)
      if (mine !== newest.current) return
      setStatements(rows)
      setFailed(false)
      setAttempt(0)
      return rows
    } catch {
      if (mine === newest.current) setFailed(true)
    }
  }, [projectId])

  useEffect(() => {
    void reload()
    return () => { newest.current++ }
  }, [reload, languageSaves])

  useEffect(() => {
    if (__DEMO__ || paused || !statements) return
    const delay = correctionReadDelay(statements, lang, attempt)
    if (delay === null) return
    // A background read never supersedes an action, an open editor or a language change.
    const mine = newest.current
    let current = true
    let timer: ReturnType<typeof setTimeout>
    let reading = false
    const ready = () => current && mine === newest.current
    const poll = async () => {
      if (!ready() || browserVisibility.isHidden() || reading) return
      reading = true
      try {
        const rows = await latest.current(projectId)
        if (ready()) setStatements(rows)
      } catch {
        // Keep the last good page. A failed read counts towards the retry limit too.
      } finally {
        if (ready()) setAttempt(attempt + 1)
      }
    }
    const schedule = () => {
      clearTimeout(timer)
      if (!browserVisibility.isHidden()) timer = setTimeout(poll, delay)
    }
    schedule()
    const stop = browserVisibility.subscribe(schedule)
    return () => {
      current = false
      clearTimeout(timer)
      stop()
    }
  }, [projectId, lang, languageSaves, statements, attempt, paused])

  return { statements, failed, reload }
}
