import type { ReactNode } from 'react'
import type { Lang } from '../languages'
import { Avatar, type AvatarTone } from './Avatar'
import { Icon } from './Icon'
import styles from './MessageBubble.module.css'

interface TranslationProps {
  label: string
  text: string
}

export function TranslationLine({ label, text }: TranslationProps) {
  return (
    <p className={styles.translation}>
      <span className={styles.translationLabel}>
        <Icon name="translate" size={14} />
        {label}
      </span>
      {text}
    </p>
  )
}

interface Props {
  name: string
  // Left out for the assistant, whose name already says what it is.
  role?: string
  time: string
  text: string
  // The language the text was written in, so a screen reader pronounces it as such.
  textLang?: Lang
  tone: AvatarTone
  mine?: boolean
  tag?: string
  translation?: TranslationProps
  // A small line above the text, such as that this message answers a question.
  note?: string
  // What goes beneath the bubble: a question's options and answers.
  children?: ReactNode
}

export function MessageBubble({ name, role, time, text, textLang, tone, mine, tag, translation, note, children }: Props) {
  const classes = [styles.message, mine && styles.mine, tone === 'assistant' && styles.assistant]
    .filter(Boolean)
    .join(' ')
  return (
    <li className={classes}>
      <Avatar name={name} tone={mine ? 'mine' : tone} />
      <div className={styles.body}>
        <div className={styles.who}>
          <strong>{name}</strong>
          {role && <span>{role}</span>}
        </div>
        <div className={styles.bubble}>
          {note && <p className={styles.note}>{note}</p>}
          <p className={styles.text} lang={textLang}>
            {text}
          </p>
          {translation && <TranslationLine {...translation} />}
        </div>
        {children}
        <div className={styles.meta}>
          <time>{time}</time>
          {tag && <span className={styles.tag}>{tag}</span>}
        </div>
      </div>
    </li>
  )
}
