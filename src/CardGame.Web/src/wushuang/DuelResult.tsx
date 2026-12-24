import { useEffect, useRef, useState } from 'react'
import { ChevronDown, ChevronUp } from 'lucide-react'
import { portrait } from '../art'
import { Modal } from '../Controls'
import { duelTactics } from '../DuelSkills'
import { HistoryPanel } from '../MatchStats'
import { affiliation, displaySeat, generals, orderedPlayers, seatTitle, victory } from '../game/board'
import type { GameSnapshot, PlayerSnapshot, RoomView } from '../game/protocol'
import './DuelResult.css'

type Match = {game:GameSnapshot; view:RoomView; skins:Record<string,string>}
type Props = Match & {close:() => void; report:() => void; leave:() => void; error:string}

const stats = [
  ['用牌','cardsUsed'], ['响应','responses'], ['伤害','damageDealt'], ['承伤','damageTaken'],
  ['回复','recovery'], ['救援','rescueCards'], ['击败','defeats'],
] as const
const previewCount = 8

function SeatResult({game,view,skins,player:p}: Match & {player:PlayerSnapshot}) {
  const [expanded, expand] = useState(false)
  const [detail, inspect] = useState<string>()
  const details = useRef<HTMLParagraphElement>(null)
  useEffect(() => { details.current?.scrollIntoView({block:'nearest'}) },[detail])
  const mine = p.seat === view.viewerSeat
  const known = mine || p.isGeneralPublic && !p.identityConcealed
  const side = affiliation(p,view.viewerSeat,game,view.room)
  const general = known ? generals(p,view.viewerSeat).primary : null
  const name = general ? seatTitle(p,view.viewerSeat,game.tableOrder) : '未公开'
  // The seats in the match report can be ordered differently from the table.
  // isHuman also describes a human opponent, so always match by seat.
  const report = view.summary?.summary.players.find(row => row.seat === p.seat)
  const tactics = known ? duelTactics(p,view.wushuangTactics) : []
  const skills = general?.skills.filter(s => s.name !== '无' &&
    !(s.id ?? s.contentId)?.startsWith('wushuang:tactic-')) ?? []
  const current = detail && (tactics.find(t => t.skillId === detail) ??
    skills.find(s => (s.id ?? s.contentId ?? s.name) === detail))
  function toggle(id:string) { inspect(detail === id ? undefined : id) }
  const more = tactics.length > previewCount
  return <article className="ws-result-seat" aria-label={name + '的战绩'} data-seat={p.seat} data-self={mine}>
    {general?.id && <img className="ws-result-portrait" alt="" src={portrait(general.id,skins,general.portraitKey)}/>}
    <header>
      <small>{displaySeat(p.seat,game.tableOrder)} 号位</small>
      <h3>{name}{mine && ' · 你'}</h3>
      <span>{side || '未公开'} · {p.isResting ? '休整' : p.isAlive ? '存活' : '阵亡'}</span>
      {!!skills.length && <div className="ws-result-skills" role="group" aria-label="武将技能">
        {skills.map(s => {
          const id = s.id ?? s.contentId ?? s.name
          return <button type="button" key={id} title={s.description} aria-expanded={detail === id}
            onClick={() => toggle(id)}>{s.name}</button>
        })}
      </div>}
    </header>
    {report && <dl>{stats.map(([label,key]) =>
      <div key={key}><dt>{label}</dt><dd>{report[key]}</dd></div>)}</dl>}
    {!!tactics.length && <div className="ws-result-tactics" role="group" aria-label={name + '的战法'}>
      <div className="ws-result-rack">
        {(expanded ? tactics : tactics.slice(0,previewCount)).map(t =>
          <button type="button" key={t.id} data-quality={t.quality} data-tactic={t.id}
            title={t.description} aria-expanded={detail === t.skillId} onClick={() => toggle(t.skillId)}>
            {t.icon}<span>{t.name}</span>
          </button>)}
      </div>
      {more && <button type="button" className="ws-result-expand" aria-expanded={expanded}
        onClick={() => { expand(!expanded); inspect(undefined) }}>
        {expanded ? <><ChevronUp/>收起战法</> : <><ChevronDown/>全部 {tactics.length} 项战法</>}
      </button>}
    </div>}
    {current && <p ref={details} role="status"><b>{current.name}</b>{current.description}</p>}
  </article>
}

export function DuelResult({game,view,skins,close,report,leave,error}:Props) {
  const [history, showHistory] = useState(false)
  return <Modal size="ws-result" title="战局已定" close={close}>
    <section className="ws-result-scroll">
      <div className="outcome">{victory(game,view.room)}</div>
      <p className="ws-result-caption">{view.room.modeName} · {view.summary?.summary.turnCount ?? game.turnNumber} 个行动回合</p>
      {orderedPlayers(game).map(player => <SeatResult key={player.seat} player={player} {...{game,view,skins}}/>)}
    </section>
    {error && <p role="alert" className="problem">{error}</p>}
    <footer className="ws-result-actions">
      <button type="button" onClick={report}>查看战报</button>
      <button type="button" onClick={() => showHistory(true)}>对局战绩</button>
      <button type="button" onClick={leave}>返回大厅</button>
    </footer>
    {history && <HistoryPanel close={() => showHistory(false)}/>}
  </Modal>
}
