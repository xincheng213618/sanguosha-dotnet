import { useEffect, useRef, useState } from 'react'
import { ArrowLeft, ArrowRight, Check, List, LoaderCircle, RotateCcw } from 'lucide-react'
import { CampaignBattle } from './Battle'
import { CardFace } from './CardFace'
import { Fullscreen, Settings } from './Controls'
import type { RoomInput, RoomView } from './game/protocol'
import type { Profile } from './preferences'
import { request } from './transport'
import './tutorial.css'

type Topic = 'Attack' | 'Dodge' | 'Recover' | 'Discard'
type Lesson = { action: Topic; title: string; instruction: string }
type Step = { view: RoomView; completed: boolean; text: string }
const illustrations = {
  Attack: ['Slash'], Dodge: ['Dodge'], Recover: ['Peach'], Discard: ['Dodge', 'Peach', 'Slash'],
}
const steps = ['壹', '贰', '叁', '肆']

export function Tutorial({ profile, close }: { profile: Profile; close: () => void }) {
  const [lessons, setLessons] = useState<Lesson[]>([])
  const [passed, mark] = useState<Topic[]>([])
  const [index, select] = useState(0)
  const [step, show] = useState<Step>()
  const [error, report] = useState('')
  const [busy, wait] = useState(false)
  const [attempt, restart] = useState(0)
  const generation = useRef(0)
  const lesson = lessons[index]

  // A late response from the previous lesson must not replace the current exercise.
  function directory() {
    generation.current++
    report('')
    wait(false)
    show(undefined)
  }
  async function open(i: number, input?: RoomInput) {
    const turn = ++generation.current
    const topic = lessons[i].action
    wait(true)
    report('')
    try {
      const next = await request<Step>('tutorial/' + topic, { body: input })
      if (turn !== generation.current) return
      if (!next.view.game) throw new Error('暂时无法进入演练，请重试。')
      if (!input) restart(n => n + 1)
      select(i)
      show(next)
      if (next.completed) mark(list => list.includes(topic) ? list : [...list, topic])
    } catch (e) {
      if (turn === generation.current) report(e instanceof Error ? e.message : '演练暂时无法继续，请重试。')
    } finally {
      if (turn === generation.current) wait(false)
    }
  }
  function load() {
    const turn = ++generation.current
    report('')
    request<Lesson[]>('tutorial')
      .then(list => { if (turn === generation.current) setLessons(list) })
      .catch(() => { if (turn === generation.current) report('课程载入失败，请重试。') })
  }
  useEffect(() => { load(); return () => { generation.current++ } }, [])

  if (!step?.view.game) return <main className="lesson-menu">
    <header className="bar game-nav">
      <button className="text-button" onClick={close}><ArrowLeft/>返回大厅</button>
      <div className="tools"><Settings profile={profile}/><Fullscreen/></div>
    </header>
    <section className="lesson-page" aria-busy={busy}>
      <h1>新手演练</h1>
      <p>任选一课，亲手完成一次操作。演练不计入战绩。</p>
      {lessons.length > 0 && <div className="lesson-list">
        {lessons.map((item, i) => <button className="lesson-link" key={item.action} onClick={() => open(i)}
          disabled={busy} aria-label={item.title}>
          <span className="lesson-seal">{steps[i]}</span>
          <span className="lesson-art" aria-hidden="true">
            {illustrations[item.action].map(kind => <CardFace key={kind} kind={kind}/>)}
          </span>
          <strong>{item.title}</strong>
          <span className="lesson-enter">{passed.includes(item.action)
            ? <><Check size={17}/>已完成 · 再练</> : <>开始演练 <ArrowRight size={16}/></>}</span>
        </button>)}
      </div>}
      {(busy || (!lessons.length && !error)) && <div className="lesson-progress" role="status">
        <LoaderCircle className="spin" size={20}/>正在布置牌桌
      </div>}
      {error && <p className="problem" role="alert">{error}
        {!lessons.length && <button className="secondary" onClick={load}>重试</button>}
      </p>}
    </section>
  </main>

  const complete = passed.length === lessons.length
  const next = lessons.findIndex((item, i) => i > index && !passed.includes(item.action))
  const upcoming = next < 0 ? lessons.findIndex(item => !passed.includes(item.action)) : next
  const banner = <aside className="lesson-banner" aria-label="演练提示">
    <header>
      <button className="text-button" onClick={directory} aria-label="课程目录"><List/>课程</button>
      <span>{index + 1} / {lessons.length}</span>
      <b>{step.completed ? complete ? '演练完成' : '本课完成' : lesson.title}</b>
    </header>
    <p role="status">{step.text}</p>
    <div className="tools">
      <button className="text-button" disabled={busy} onClick={() => open(index)} aria-label="重练本课"><RotateCcw/>重练</button>
      {step.completed && <button className="primary" disabled={busy}
        onClick={() => upcoming < 0 ? close() : open(upcoming)}>
        {upcoming < 0 ? '返回大厅' : '下一课'}<ArrowRight size={16}/>
      </button>}
    </div>
  </aside>
  return <div className={'lesson-table' + (step.completed ? ' complete' : '')}>
    <CampaignBattle key={attempt} profile={profile} view={step.view} game={step.view.game} hideExit
      submit={command => { if (!busy && !step.completed) void open(index, command) }}
      busy={busy || step.completed} error={error} dismiss={() => report('')} onBack={close} onFinish={close}
      controls={<button className="text-button" onClick={close} aria-label="退出演练"><ArrowLeft/><span>退出演练</span></button>}
      banner={banner}/>
  </div>
}
