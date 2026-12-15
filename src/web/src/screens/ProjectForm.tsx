import { useEffect, useRef, useState, type ChangeEvent, type FormEvent } from 'react'
import { Navigate, useNavigate, useParams } from 'react-router-dom'
import { ApiError, type ConsultantErrorKey } from '../api/client'
import { Page, PageTitle } from '../components/AppShell'
import { Button } from '../components/Button'
import { NoticeBox } from '../components/Card'
import { Switch, TextArea, TextInput } from '../components/Field'
import { DEFAULT_LANG } from '../languages'
import type { ProjectDraft } from '../state/context'
import { roomPath } from '../state/roomRules'
import { useStore } from '../state/store'
import { fill } from '../strings'
import { consultant as c } from '../strings/consultant'
import { demoProjectForm } from '../strings/demo'
import { ConfirmDialog, TypeNameDialog } from './PeopleDialogs'
import { cleanDraft, emptyDraft, formGroups, INSTRUCTIONS_LIMIT, PROJECT_LIMITS, validateDraft } from './projectFormRules'
import styles from './ProjectForm.module.css'

// Create a project, or edit one: the same form, prefilled when editing.
export default function ProjectForm() {
  const { projectId } = useParams()
  const { createProject, saveProject, getProject, deleteProject, uploadProjectImage, removeProjectImage, projectImageUrl } =
    useStore()
  const navigate = useNavigate()
  const destination = projectId ? roomPath(projectId) : '/'
  const instructions = useRef<HTMLDetailsElement>(null)
  const t = c.projectForm
  const [draft, setDraft] = useState<ProjectDraft | null>(projectId ? null : emptyDraft())
  // The saved titles: what must be typed to delete, whatever the form holds now.
  const [savedTitle, setSavedTitle] = useState<ProjectDraft['title'] | null>(null)
  const [deleting, setDeleting] = useState<{ busy: boolean; error: ConsultantErrorKey | null } | null>(null)
  const [shown, setShown] = useState(false)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ConsultantErrorKey | null>(null)
  const [gone, setGone] = useState(false)
  // The project image changes at once, apart from Save.
  const [imageVersion, setImageVersion] = useState<string | null>(null)
  const [imageBusy, setImageBusy] = useState(false)
  const [imageError, setImageError] = useState<ConsultantErrorKey | null>(null)
  const [imageNote, setImageNote] = useState<string | null>(null)
  const [removing, setRemoving] = useState(false)
  const [removeError, setRemoveError] = useState<ConsultantErrorKey | null>(null)
  const [focusFile, setFocusFile] = useState(false)
  const fileRef = useRef<HTMLInputElement>(null)

  useEffect(() => {
    if (!projectId) return
    let current = true
    getProject(projectId).then(
      (project) => {
        if (!current) return
        setDraft({
          title: project.title,
          intro: project.intro,
          instructions: project.instructions,
          leadMayConsult: project.leadMayConsult,
        })
        setImageVersion(project.imageVersion)
        setSavedTitle(project.title)
      },
      (error: unknown) => {
        if (!current) return
        // A project that is gone sends Burak back to his list.
        if (error instanceof ApiError && error.status === 404) setGone(true)
        else setFailure(error instanceof ApiError ? error.consultantKey : 'generic')
      },
    )
    return () => {
      current = false
    }
    // Loaded once per project: the store's functions change identity as the demo state changes.
  }, [projectId])

  // After a removal the Remove button is gone: focus goes to the file field, not to the page.
  useEffect(() => {
    if (!focusFile) return
    fileRef.current?.focus()
    setFocusFile(false)
  }, [focusFile])

  if (gone) return <Navigate to="/" replace />

  const errors = draft ? validateDraft(draft) : {}
  const editing = projectId !== undefined

  const change = (kind: 'title' | 'intro' | 'instructions', lang: keyof ProjectDraft['title'], value: string) => {
    if (!draft) return
    setDraft({ ...draft, [kind]: { ...draft[kind], [lang]: value } })
    setFailure(null)
  }

  const chooseImage = async (event: ChangeEvent<HTMLInputElement>) => {
    const input = event.currentTarget
    const file = input.files?.[0]
    if (!file || !projectId || imageBusy) return
    setImageBusy(true)
    setImageError(null)
    setImageNote(null)
    try {
      setImageVersion(await uploadProjectImage(projectId, file))
      setImageNote(t.imageSaved)
    } catch (error) {
      setImageError(error instanceof ApiError ? error.consultantKey : 'generic')
    } finally {
      setImageBusy(false)
      // So that choosing the same file again, after a refusal, still counts as a change.
      input.value = ''
    }
  }

  const removeImage = async () => {
    if (!projectId || imageBusy) return
    setImageBusy(true)
    setRemoveError(null)
    try {
      await removeProjectImage(projectId)
      setImageVersion(null)
      setImageError(null)
      setImageNote(t.imageRemoved)
      setRemoving(false)
      setFocusFile(true)
    } catch (error) {
      setRemoveError(error instanceof ApiError ? error.consultantKey : 'generic')
    } finally {
      setImageBusy(false)
    }
  }

  const confirmDelete = async (typed: string) => {
    if (!projectId) return
    setDeleting({ busy: true, error: null })
    try {
      const rewritten = await deleteProject(projectId, typed)
      // The list says what happened only when something is left to know.
      navigate('/', { replace: true, state: rewritten ? undefined : { fileNotRewritten: true } })
    } catch (error) {
      setDeleting({ busy: false, error: error instanceof ApiError ? error.consultantKey : 'generic' })
    }
  }

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (!draft || busy) return
    setShown(true)
    if (Object.keys(errors).length > 0) {
      if (instructions.current && Object.values(errors).includes('instructionsTooLong')) {
        instructions.current.open = true
      }
      return
    }
    setBusy(true)
    setFailure(null)
    try {
      const clean = cleanDraft(draft)
      if (projectId) await saveProject(projectId, clean)
      else await createProject(clean)
      navigate(destination)
    } catch (error) {
      setFailure(error instanceof ApiError ? error.consultantKey : 'generic')
      setBusy(false)
    }
  }

  const limits = {
    title: String(PROJECT_LIMITS.title),
    intro: String(PROJECT_LIMITS.intro),
    instructions: String(INSTRUCTIONS_LIMIT),
  }
  const message = (key: string | undefined) =>
    key === undefined
      ? null
      : fill(t[key as keyof typeof t], {
          max: key.startsWith('title') ? limits.title : key.startsWith('instructions') ? limits.instructions : limits.intro,
        })

  return (
    <Page narrow>
      <PageTitle
        title={editing ? t.editTitle : t.createTitle}
        sub={editing ? t.editSub : t.createSub}
      />
      {failure && !draft && <NoticeBox tone="amber">{c.errors[failure]}</NoticeBox>}
      {!draft && !failure && <p role="status">{t.loading}</p>}
      {draft && (
        <form className={styles.form} onSubmit={submit} noValidate>
          {formGroups().map(({ lang, label }) => {
            const titleError = shown ? message(errors[`title.${lang}`]) : null
            const introError = shown ? message(errors[`intro.${lang}`]) : null
            return (
              <fieldset key={lang} className={styles.group}>
                <legend>{label}</legend>
                <label htmlFor={`title-${lang}`}>{t.titleLabel}</label>
                <TextInput
                  id={`title-${lang}`}
                  value={draft.title[lang]}
                  onChange={(event) => change('title', lang, event.target.value)}
                  aria-invalid={titleError ? true : undefined}
                  aria-describedby={`title-${lang}-note`}
                />
                <p id={`title-${lang}-note`} className={titleError ? styles.error : styles.hint}>
                  {titleError ?? fill(t.titleHint, { max: limits.title })}
                </p>
                <label htmlFor={`intro-${lang}`}>{t.introLabel}</label>
                <TextArea
                  id={`intro-${lang}`}
                  rows={6}
                  value={draft.intro[lang]}
                  onChange={(event) => change('intro', lang, event.target.value)}
                  aria-invalid={introError ? true : undefined}
                  aria-describedby={`intro-${lang}-note`}
                />
                <p id={`intro-${lang}-note`} className={introError ? styles.error : styles.hint}>
                  {introError ?? fill(t.introHint, { max: limits.intro })}
                </p>
              </fieldset>
            )
          })}
          <section className={styles.group} aria-labelledby="project-consult-title">
            <h2 id="project-consult-title" className={styles.groupTitle}>
              {t.consultLabel}
            </h2>
            <p className={styles.hint}>{t.consultHint}</p>
            <Switch
              checked={draft.leadMayConsult === true}
              onChange={(on) => setDraft({ ...draft, leadMayConsult: on })}
              label={t.consultLabel}
            />
          </section>
          <details ref={instructions} className={styles.instructions}>
            <summary className={styles.groupTitle}>{t.instructionsTitle}</summary>
            <div className={styles.field}>
              <p className={styles.hint}>{t.instructionsHint}</p>
              {formGroups().map(({ lang, label }) => {
                const error = shown ? message(errors[`instructions.${lang}`]) : null
                return (
                  <div key={lang} className={styles.field}>
                    <label htmlFor={`instructions-${lang}`}>{label}</label>
                    <TextArea
                      id={`instructions-${lang}`}
                      rows={6}
                      value={draft.instructions?.[lang] ?? ''}
                      onChange={(event) => change('instructions', lang, event.target.value)}
                      aria-invalid={error ? true : undefined}
                      aria-describedby={`instructions-${lang}-note`}
                    />
                    <p id={`instructions-${lang}-note`} className={error ? styles.error : styles.hint}>
                      {error ?? fill(t.instructionsHintLimit, { max: limits.instructions })}
                    </p>
                  </div>
                )
              })}
            </div>
          </details>
          {editing && projectId && (
            <section className={styles.group} aria-labelledby="project-image-title">
              <h2 id="project-image-title" className={styles.groupTitle}>
                {t.imageTitle}
              </h2>
              {__DEMO__ && <NoticeBox>{demoProjectForm.imageNote}</NoticeBox>}
              {imageVersion ? (
                <img
                  className={styles.preview}
                  src={projectImageUrl(projectId, imageVersion)}
                  alt={t.imageAlt}
                />
              ) : (
                <p className={styles.hint}>{t.imageNone}</p>
              )}
              <label htmlFor="project-image">
                {imageBusy ? t.imageUploading : imageVersion ? t.imageReplace : t.imageChoose}
              </label>
              <input
                ref={fileRef}
                id="project-image"
                className={styles.file}
                type="file"
                accept="image/png,image/jpeg,image/webp"
                aria-describedby="project-image-note"
                onChange={chooseImage}
              />
              <p id="project-image-note" className={styles.hint}>
                {t.imageHint} {t.imageDecoration}
              </p>
              {/* A refusal is an alert; a success is a status. Each is announced once. The field
                  stays enabled while uploading so keyboard focus is never lost. */}
              {imageError && (
                <div role="alert">
                  <NoticeBox tone="amber">{c.errors[imageError]}</NoticeBox>
                </div>
              )}
              <p role="status" className={styles.hint}>
                {imageError ? '' : imageNote}
              </p>
              {imageVersion && (
                <div className={styles.actions}>
                  <Button variant="secondary" disabled={imageBusy} onClick={() => setRemoving(true)}>
                    {t.imageRemove}
                  </Button>
                </div>
              )}
            </section>
          )}
          {failure && (
            <div role="alert">
              <NoticeBox tone="amber">{c.errors[failure]}</NoticeBox>
            </div>
          )}
          <div className={styles.actions}>
            <Button variant="primary" type="submit" disabled={busy}>
              {busy ? t.saving : editing ? t.save : t.create}
            </Button>
            <Button variant="quiet" to={destination}>
              {t.cancel}
            </Button>
          </div>
        </form>
      )}
      {/* Apart from the form, so it is never taken for one of its buttons. */}
      {draft && savedTitle && (
        <section className={`${styles.group} ${styles.deleteSection}`} aria-labelledby="project-delete-title">
          <h2 id="project-delete-title" className={styles.groupTitle}>
            {t.deleteSectionTitle}
          </h2>
          <p className={styles.hint}>{t.deleteSectionNote}</p>
          <div className={styles.actions}>
            <Button variant="secondary" icon="remove" className={styles.danger} onClick={() => setDeleting({ busy: false, error: null })}>
              {t.deleteButton}
            </Button>
          </div>
        </section>
      )}
      {deleting && savedTitle && (
        <TypeNameDialog
          title={fill(t.deleteTitle, { name: savedTitle[DEFAULT_LANG] })}
          body={t.deleteBody}
          typeLabel={fill(t.deleteTypeLabel, { name: savedTitle[DEFAULT_LANG] })}
          names={Object.values(savedTitle)}
          confirmLabel={deleting.busy ? t.deleting : t.deleteConfirm}
          busy={deleting.busy}
          error={deleting.error}
          onConfirm={(typed) => void confirmDelete(typed)}
          onClose={() => setDeleting(null)}
        />
      )}
      {removing && (
        <ConfirmDialog
          title={t.imageRemoveTitle}
          body={t.imageRemoveBody}
          confirmLabel={imageBusy ? t.imageRemoving : t.imageRemoveConfirm}
          danger
          busy={imageBusy}
          error={removeError}
          onConfirm={removeImage}
          onClose={() => {
            setRemoving(false)
            setRemoveError(null)
          }}
        />
      )}
    </Page>
  )
}
