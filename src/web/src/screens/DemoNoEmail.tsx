import { NoticeBox } from '../components/Card'
import { sampleSignInCode } from '../state/demoStore'
import { fill } from '../strings'
import { useDemoT } from '../strings/demo'

// Demo only: the email form must not look as if it sent anything.
export function DemoNoEmail({ requested = false }: { requested?: boolean }) {
  const { sample } = useDemoT()
  return <NoticeBox tone="amber">{requested ? fill(sample.code, { code: sampleSignInCode }) : sample.noEmail}</NoticeBox>
}
