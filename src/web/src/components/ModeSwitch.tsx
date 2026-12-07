import { useId } from 'react'
import type { AiMode } from '../state/context'
import { AI_MODES } from '../state/aiMode'
import { Icon } from './Icon'
import styles from './ModeSwitch.module.css'

interface Props {
  label: string
  value: AiMode
  onChange: (mode: AiMode) => void
  // The name of each option and the short line under it, in the reader's language.
  names: Record<AiMode, string>
  help: Record<AiMode, string>
  disabled?: boolean
  // Keeps the label for screen readers when a heading already says it.
  hideLabel?: boolean
}

// Burak's AI mode: one choice of three, each with a line that says what it does. One group of
// radio buttons, so a keyboard moves through it with the arrow keys. Used in the participants
// panel on desktop and in the dialog on phones.
export function ModeSwitch({ label, value, onChange, names, help, disabled, hideLabel }: Props) {
  const name = useId()
  return (
    <fieldset className={styles.group} disabled={disabled}>
      <legend className={hideLabel ? styles.hidden : styles.legend}>{label}</legend>
      {AI_MODES.map((mode) => (
        <label key={mode} className={`${styles.option} ${value === mode ? styles.selected : ''}`}>
          <input
            type="radio"
            name={name}
            className={styles.input}
            checked={value === mode}
            onChange={() => onChange(mode)}
          />
          <span className={styles.text}>
            <span className={styles.name}>{names[mode]}</span>
            <span className={styles.help}>{help[mode]}</span>
          </span>
          {value === mode && <Icon name="check" size={18} />}
        </label>
      ))}
    </fieldset>
  )
}
