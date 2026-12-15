import { Link, useLocation } from 'react-router-dom'
import { Page, PageTitle } from '../components/AppShell'
import { Button } from '../components/Button'
import { Card, Empty, NoticeBox } from '../components/Card'
import { Icon } from '../components/Icon'
import { roomPath } from '../state/roomRules'
import { useStore } from '../state/store'
import { useT } from '../strings'
import { consultant as c } from '../strings/consultant'
import styles from './Projects.module.css'

// The explicit list remains available even for an owner with just one project.
// Every project opens its room. Burak's cards also lead to the project's People and its edit form.
export default function Projects() {
  const { me, projects, projectsError, notice, reloadProjects } = useStore()
  const { t, pick } = useT()
  // Burak's list is in English, with his own wording.
  const consultant = me?.isConsultant === true
  // Left by the project form after a deletion the server could not finish tidying.
  const state = useLocation().state as { fileNotRewritten?: boolean } | null

  return (
    <Page>
      <PageTitle
        title={consultant ? c.projects.title : t.projects.title}
        sub={consultant ? c.projects.sub : t.projects.sub}
        aside={
          consultant && (
            <Button variant="primary" icon="add" to="/projects/new">
              {c.projects.create}
            </Button>
          )
        }
      />
      {notice && (
        <div className={styles.notice}>
          <NoticeBox tone="amber">{t.notices[notice]}</NoticeBox>
        </div>
      )}
      {consultant && state?.fileNotRewritten && (
        <div className={styles.notice}>
          <NoticeBox tone="amber">{c.fileNotRewritten}</NoticeBox>
        </div>
      )}
      {projectsError && (
        <>
          <div className={styles.notice} role="alert">
            <NoticeBox tone="amber">{t.errors[projectsError]}</NoticeBox>
          </div>
          <Button onClick={() => void reloadProjects?.()}>{t.app.tryAgain}</Button>
        </>
      )}
      {projects === null && !projectsError && <p role="status">{t.app.loading}</p>}
      {projects?.length === 0 && <Empty>{consultant ? c.projects.empty : t.projects.empty}</Empty>}
      <ul className={styles.list}>
        {projects?.map((project) => {
          const heading = (
            <div className={styles.top}>
              <span className={styles.icon}>
                <Icon name="idea" size={24} />
              </span>
              <div className={styles.name}>
                <h2 id={`project-${project.id}`}>{pick(project.title).text}</h2>
              </div>
            </div>
          )
          const lead = project.lead && <p className={styles.lead}>{pick(project.lead).text}</p>

          // An owner's card is one link to the room. Burak's has three buttons, so it cannot be.
          if (!consultant) {
            return (
              <li key={project.id}>
                <Link
                  className={styles.cardLink}
                  to={roomPath(project.id)}
                  aria-labelledby={`project-${project.id} open-${project.id}`}
                >
                  <Card className={styles.project}>
                    {heading}
                    {lead}
                    <span className={styles.open} id={`open-${project.id}`}>
                      {t.projects.open}
                      <Icon name="arrowRight" size={18} />
                    </span>
                  </Card>
                </Link>
              </li>
            )
          }
          return (
            <li key={project.id}>
              <Card className={styles.project}>
                {heading}
                {lead}
                <Button variant="quiet" className={styles.open} iconRight="arrowRight" to={roomPath(project.id)}>
                  {t.projects.open}
                </Button>
                <div className={styles.actions}>
                  <Button variant="quiet" icon="people" to={roomPath(project.id, 'people')}>
                    {c.projects.people}
                  </Button>
                  <Button variant="quiet" icon="idea" to={roomPath(project.id, 'idea-page')}>
                    {c.projects.ideaPage}
                  </Button>
                  <Button variant="quiet" icon="edit" to={roomPath(project.id, 'edit')}>
                    {c.projects.edit}
                  </Button>
                </div>
              </Card>
            </li>
          )
        })}
      </ul>
    </Page>
  )
}
