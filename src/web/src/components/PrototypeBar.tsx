import { useNavigate } from 'react-router-dom'
import { useDemoStore } from '../state/demoStore'
import { forgetUnsent } from '../state/unsentText'
import { useT } from '../strings'
import { useDemoT } from '../strings/demo'
import { Icon } from './Icon'
import { useIsDesktop } from './useIsDesktop'
import styles from './PrototypeBar.module.css'

// Prototype-only controls. The real app has no "View as": each person has
// their own device and invite link.
export function PrototypeBar() {
  const { state, viewer, dispatch } = useDemoStore()
  const { t, personName } = useT()
  const d = useDemoT().preview
  const navigate = useNavigate()
  const isDesktop = useIsDesktop()

  const people = Object.values(state.people).filter((person) => person.role !== 'assistant' && !person.deleted)

  const reset = () => {
    Object.keys(state.people).forEach((id) => forgetUnsent(id))
    dispatch({ type: 'reset' })
    navigate('/')
  }

  return (
    <div className={styles.bar}>
      <span className={styles.tag}>
        <Icon name="info" size={16} />
        <span className={styles.long}>{d.label}</span>
        <span className={styles.short}>{d.short}</span>
      </span>
      <span className={styles.explain}>{d.explain}</span>
      {state.signedIn && (
      <label className={styles.viewAs}>
        <span>{d.viewAs}</span>
        <select
          aria-label={d.viewAs}
          value={viewer.id}
          onChange={(event) => dispatch({ type: 'viewAs', id: event.target.value })}
        >
          {people.map((person) => (
            <option key={person.id} value={person.id}>
              {personName(person)}
              {/* On phones the name alone fits; the role would be cut off. */}
              {isDesktop && ` · ${t.roles[person.role]}`}
            </option>
          ))}
        </select>
      </label>
      )}
      <button type="button" className={styles.reset} onClick={reset}>
        <Icon name="reset" size={16} />
        <span>{d.reset}</span>
      </button>
    </div>
  )
}
