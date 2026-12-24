import { useEffect, useState } from 'react'
import { ArrowLeft, Check, ChevronsRight, CircleHelp, Flag, Layers, ScrollText, X } from 'lucide-react'
import { factions, outcomes, phases, portrait, roles, rolesInfo } from './art'
import { ErrorNote, Fullscreen, Modal, Settings } from './Controls'
import { Rules } from './Library'
import { DisconnectedSeats, LinkBadge, type LobbyProps } from './Lobby'
import { useLiveTable } from './useEffects'
import { useDecision, type Decision } from './game/useDecision'
import { describe, type VisibleTable } from './game/visible'
import type { GameSnapshot, PlayerSnapshot, RoomView } from './game/protocol'
import type { Preferences } from './preferences'
import { CardFace, Table } from './Table'

function Draft({ d, me, prefs }: {d: Decision; me: PlayerSnapshot; prefs: Preferences}) {
  const chosen = d.selectedAction?.general
  return <section className="draft" aria-label="选择武将">
    <h1>择将出征</h1>
    {me.role && <p className="draft-role"><b>{roles[me.role]}</b>{rolesInfo[me.role]}</p>}
    <div className="offer">
      {d.options.map(a => a.general && <button className="candidate" key={a.id}
        aria-label={a.general.name} aria-pressed={chosen?.id === a.general.id} disabled={d.disabled}
        onClick={() => d.selectAction(a.id)}>
        <div className="candidate-art">
          <img src={portrait(a.general.id, prefs.skins)} alt=""/>
          <span className={'tag ' + a.general.factionId}>{factions[a.general.factionId ?? ''] ?? '群'}</span>
          <h2>{a.general.name}</h2>
          <span className="base-hp" title="基础体力">{'♦'.repeat(a.general.baseHp)}</span>
          {chosen?.id === a.general.id && <span className="picked"><Check/></span>}
        </div>
        <div className="abilities">
          {a.general.skills.map(s => <p key={s.id ?? s.name}><b>{s.name}</b>{s.description}</p>)}
        </div>
      </button>)}
    </div>
    <button className="primary deploy" disabled={!d.canConfirm} onClick={d.confirm}>
      {chosen ? '确认出征' : '请选择武将'}
    </button>
  </section>
}

function Prompt({ d }: {d: Decision}) {
  if (!d.prompt) return <p className="waiting-action">等待其他玩家行动</p>
  const play = d.prompt.kind === 'PlayCard'
  const payments = d.extraCards
  return <div className="decision" aria-label="当前操作" data-prompt={d.prompt.kind}>
    <div className="hint" role="status">
      {d.hasSelection && !play && d.prompt.prompt !== d.hint && <small>{d.prompt.prompt}</small>}
      <span>{d.hint}</span>
    </div>
    {payments.length > 0 && <div className="available-materials">
      {payments.map(m => <button aria-pressed={d.selectedCards.includes(m.id)} disabled={d.disabled} key={m.id}
        aria-label={m.label} title={m.label} onClick={() => d.selectCard(m.id)}>
        {m.card && <CardFace card={m.card}/>}<span>{m.label.split(' · ')[0]}</span>
      </button>)}
    </div>}
    {d.options.length > 0 && <div className="action-options">
      {d.options.map(a => <button key={a.id} aria-pressed={d.selectedAction?.id === a.id} disabled={d.disabled}
        className={a.isDecline ? 'decline' : ''} onClick={() => d.submitAction(a.id)}>{a.label}</button>)}
    </div>}
    {(play || d.hasSelection || d.canConfirm || !d.options.length) && <div className="actions">
      <button className="primary" disabled={!d.canConfirm} onClick={d.confirm}>{d.confirmLabel}</button>
      <button className="secondary" disabled={!d.hasSelection || d.disabled} onClick={d.clear}>取消</button>
      {d.endAction && <button className="secondary" disabled={d.disabled} onClick={d.endPlay}>结束出牌</button>}
    </div>}
  </div>
}

function Journal({table, close}: {table: VisibleTable; close: () => void}) {
  return <aside className="journal" aria-label="战报">
    <header className="bar"><h2>战报</h2><button className="icon" aria-label="关闭战报" onClick={close}><X/></button></header>
    <div className="log">
      {table.log.length === 0 && <p>等待开战</p>}
      {table.log.slice().reverse().map(c => <p key={c.sequence} className={c.kind}>
        <span>{c.sequence}</span>{describe(c,table.players)}</p>)}
    </div>
  </aside>
}

function Result({game, close, leave, error}: {game: GameSnapshot; close: () => void; leave: () => void; error: string}) {
  return <Modal title="战局已定" close={close}>
    <div className="outcome">{outcomes[game.winner] ?? '本局结束'}</div>
    {game.players.map(p => <div className="result" key={p.seat}>
      <b>{p.seat + 1} · {p.generalName}</b><span>{p.role ? roles[p.role] : '未公开'}</span>
      <small>{p.isAlive ? '存活' : '阵亡'}</small>
    </div>)}
    {error && <p className="problem">{error}</p>}
    <button className="primary wide" onClick={leave}>返回大厅</button>
  </Modal>
}

export function Battle({ session, profile, view, game }: LobbyProps & { view: RoomView; game: GameSnapshot }) {
  const { prefs } = profile
  const { host, table, playing, skip, failed } = useLiveTable(view, game, prefs)
  const d = useDecision(view, session.submit, session.busy || playing || !!session.uncertain || session.status === 'offline')
  const me = game.players.find(p => p.seat === view.viewerSeat)!
  const draft = d.prompt?.kind === 'SelectGeneral'
  const [panel, setPanel] = useState<'journal' | 'exit' | 'rules' | null>(null)
  const [summary, setSummary] = useState(true)
  const finished = !playing && view.room.phase === 'Completed'
  const choosing = !playing && game.status === 'AwaitingHumanGeneralSelection'
  const current = table.players.find(p => p.seat === table.current)
  function close() { setPanel(null) }
  useEffect(() => {
    function key(event: KeyboardEvent) {
      if (event.repeat || event.isComposing || document.querySelector('dialog[open]') ||
        (event.target instanceof HTMLElement && event.target.closest('input,select,textarea'))) return
      if (d.aiming) {
        if (event.key === 'Escape') d.finishAim()
        if (event.key === 'Enter' || event.key === ' ') event.preventDefault()
        return
      }
      if (event.key === 'Escape') { if (panel) close(); else d.clear(); return }
      if (event.key === ' ' && playing) { event.preventDefault(); skip(); return }
      if (d.disabled || !d.prompt) return
      if (event.key === 'Enter' && (event.ctrlKey || !(event.target instanceof HTMLButtonElement) || d.canConfirm)) {
        event.preventDefault()
        if (event.ctrlKey) d.endPlay()
        else d.confirm()
      } else if (/^[1-9]$/.test(event.key) && !event.ctrlKey && !event.altKey && !event.metaKey) {
        const index = Number(event.key) - 1
        if (draft && d.options[index]) d.selectAction(d.options[index].id)
        else if (me.hand[index]) d.selectCard(me.hand[index].id)
      }
    }
    window.addEventListener('keydown', key)
    return () => window.removeEventListener('keydown', key)
  })

  const controls = playing ? <button className="secondary skip" onClick={skip}>跳过演出<ChevronsRight size={17}/></button>
    : finished ? <button className="primary" onClick={() => setSummary(true)}>查看战果</button>
    : choosing ? <p className="waiting-action">等待其他玩家选将</p> : <Prompt d={d}/>

  return <main className={'battle' + (draft ? ' drafting' : '')}>
    <header className="bar game-nav">
      <div className="tools">
        <button className="text-button" aria-label="离开" onClick={() => finished ? session.leave() : setPanel('exit')}>
          <ArrowLeft/> <span>离开</span></button>
        <b className="table-title">{view.room.modeName}</b>
        <small className="room-number">{view.room.id}</small>
        <LinkBadge status={session.status}/>
        <DisconnectedSeats session={session} view={view}/>
      </div>
      {!draft && !choosing && <div className="turn-info">
        <span>{playing ? '演出中' : finished ? '终局' : '第 ' + game.turnNumber + ' 回合'}</span>
        {current && <b>{current.generalName}</b>}
        {!playing && !finished && <span>{phases[game.phase]}</span>}
      </div>}
      <div className="tools">
        {!draft && <><span className="pile" title="牌堆 / 弃牌堆"><Layers size={16}/>{table.piles?.draw ?? '—'} / {table.piles?.discard ?? '—'}</span>
          <button className="icon" title="战报" aria-label="战报" onClick={() => setPanel(panel === 'journal' ? null : 'journal')}><ScrollText/></button></>}
        <button className="icon help" title="规则" aria-label="规则" onClick={() => setPanel('rules')}><CircleHelp/></button>
        <Settings profile={profile}/><Fullscreen/>
      </div>
    </header>
    {draft ? <Draft d={d} me={me} prefs={prefs}/> :
      <Table table={table} prefs={prefs} viewer={view.viewerSeat} seats={view.seats} order={game.tableOrder}
        decision={d} controls={controls}/>}
    <div className="fx-host" aria-hidden="true" ref={host}/>
    {panel === 'journal' && <Journal table={table} close={close}/>}
    {panel === 'rules' && <Rules close={close}/>}
    {panel === 'exit' && <Modal title="离开对局" close={close}>
      <p>{view.room.humans === 1 ? '离开后本局结束，无法继续。' : '离开后，AI 会接管你的座位，本局无法重新加入。'}</p>
      <p className="muted">刷新当前标签页可以恢复座位。</p>
      {session.error && <p className="problem">{session.error}</p>}
      <div className="row leave"><button className="secondary" onClick={close}>继续对局</button>
        <button className="primary grow" onClick={session.leave} disabled={session.busy}><Flag size={16}/>确认离开</button></div>
    </Modal>}
    {finished && summary && <Result game={game} close={() => setSummary(false)} leave={session.leave} error={session.error}/>}
    {session.uncertain ? <div className="notice" role="alert">未收到操作回执
      <button className="secondary" disabled={session.busy} onClick={() => session.submit(session.uncertain!)}>重试原操作</button></div>
      : <ErrorNote text={session.error} dismiss={session.dismiss}/>}
    {failed && prefs.effects && <div className="fx-warning">特效加载失败，仍可正常出牌</div>}
  </main>
}
