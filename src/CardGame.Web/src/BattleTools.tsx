import { memo, useLayoutEffect, useRef, useState } from 'react'
import { ChevronLeft, ChevronRight, Search, X } from 'lucide-react'
import { Modal } from './Controls'
import { displaySeat, orderedPlayers, seatTitle } from './game/board'
import { describe, recordName } from './game/visible'
import { cardPip } from './game/materials'
import { reportCategories } from './game/tableTools'
import type { BattleCue, GameSnapshot, RoomView } from './game/protocol'

const roles = {Loyalist:'忠臣', Rebel:'反贼', Renegade:'内奸'}

// This component exists only for a still-hidden seat. Its private annotation
// and any open picker disappear together on reveal, death or a room change.
export function IdentityGuess({number}: {number:number}) {
  const [mark, guess] = useState<keyof typeof roles>()
  const [open, show] = useState(false)
  function choose(role?:keyof typeof roles) { guess(role); show(false) }
  const label = '标记 ' + number + ' 号位身份'
  return <>
    <button className={'identity-seal guess ' + (mark ?? 'hidden-role')} aria-haspopup="dialog"
      aria-label={label + (mark ? ' · 猜测为' + roles[mark] : '')}
      title={(mark ? '你猜测为' + roles[mark] : '点击标记身份') + '，仅本机可见'} onClick={() => show(true)}>
      {mark ? roles[mark][0] : '?'}
    </button>
    {open && <Modal title={label} close={() => show(false)} size="identity-picker">
      <p>你的猜测仅在本机显示，身份公开后自动清除。</p>
      <div className="guess-choices">
        {(Object.keys(roles) as (keyof typeof roles)[]).map(role =>
          <button key={role} className={'secondary ' + role} aria-pressed={role === mark}
            onClick={() => choose(role)}>{roles[role]}</button>)}
        <button className="secondary" disabled={!mark} onClick={() => choose()}>清除标记</button>
      </div>
    </Modal>}
  </>
}

function recordText(cue:BattleCue, game:GameSnapshot) {
  const text = describe(cue,game.players,false,game)
  const card = cue.publicCard
  const pip = card && card.suit !== 'None' ? cardPip(card) : ''
  return {text, pip:pip && !text.includes(pip) ? ' ' + pip : ''}
}

function RecordLine({cue,game}: {cue:BattleCue; game:GameSnapshot}) {
  const {text,pip} = recordText(cue,game)
  const name = recordName(game,cue.sourceSeat,cue.actorName)
  const actor = name && text.startsWith(name) ? name : ''
  const card = cue.publicCard
  return <p className={cue.kind}>
    {actor && <strong>{actor}</strong>}{text.slice(actor.length)}
    {card && pip && <span className={card.suit === 'Heart' || card.suit === 'Diamond' ? 'red' : 'black'}>{pip}</span>}
  </p>
}

// The in-table view is intentionally bounded. Full history, search and
// event filters remain available through the journal and its keyboard shortcut.
export const LiveRecord = memo(function LiveRecord({entries,game,viewer,room}: {
  entries:BattleCue[]; game:GameSnapshot; viewer:number; room?:RoomView
}) {
  const [seat, follow] = useState<number>()
  const [showRoom, openRoom] = useState(false)
  const [collapsed, collapse] = useState(false)
  const box = useRef<HTMLDivElement>(null)
  const bottom = useRef(true)
  const offset = useRef(0)
  const rows = entries.filter(c => seat == null || c.sourceSeat === seat || c.originSeat === seat || c.targetSeats.includes(seat)).slice(-48)
  useLayoutEffect(() => {
    if (box.current && !collapsed) box.current.scrollTop = bottom.current ? box.current.scrollHeight : offset.current
  },[seat,entries,showRoom,collapsed])
  return <aside className="live-record" aria-label="牌局记录" data-collapsed={room && collapsed || undefined}>
    {room ? <>
      <button className="ws-fold-record" aria-label={collapsed ? '展开牌局记录' : '收起牌局记录'}
        aria-expanded={!collapsed} onClick={() => collapse(!collapsed)}>
        {collapsed ? <ChevronLeft/> : <ChevronRight/>}
      </button>
      <header>
        <button aria-pressed={!showRoom} onClick={() => openRoom(false)}>牌局</button>
        <button aria-pressed={showRoom} onClick={() => openRoom(true)}>房间</button>
      </header>
    </> : <header><b>牌局记录</b><small>第 {game.turnNumber} 回合</small></header>}
    {room && showRoom ? <div className="ws-room" tabIndex={0}>
      <h3>{room.room.name}</h3><small>房间号 {room.room.id}</small>
      {orderedPlayers(game).map(p => {
        const member = room.seats.find(s => s.seat === p.seat)
        const name = member?.name || p.name
        return <section key={p.seat}>
          <b>{displaySeat(p.seat,game.tableOrder)} 号位　{name}{p.seat === viewer && '（你）'}</b>
          <p>{member?.kind === 'Ai' || !p.isHuman ? 'AI' : member?.isHost ? '房主' : '玩家'} · {seatTitle(p,viewer,game.tableOrder)}</p>
        </section>
      })}
      {!!room.messages.length && <><h3>房间动态</h3>
        {room.messages.slice(-12).reverse().map((m,i) => <p key={i}>{m}</p>)}
      </>}
    </div> : <>
    <nav aria-label="按座次查看">
      <button aria-pressed={seat == null} onClick={() => { bottom.current = true; follow(undefined) }}>全</button>
      {orderedPlayers(game).map(p => {
        const number = displaySeat(p.seat,game.tableOrder)
        return <button key={p.seat} aria-pressed={p.seat === seat} title={seatTitle(p,viewer,game.tableOrder)}
          aria-label={'仅看 ' + number + ' 号位'} onClick={() => {
            bottom.current = true
            follow(p.seat === seat ? undefined : p.seat)
          }}>{game.wushuang ? ['一','二'][number-1] ?? number : p.seat === viewer ? '我' : number}</button>
      })}
    </nav>
    <div className="record-lines" ref={box} tabIndex={0} onScroll={e => {
      const el = e.currentTarget
      if (!el.clientHeight) return
      offset.current = el.scrollTop
      bottom.current = el.scrollHeight - el.clientHeight - el.scrollTop < 12
    }}>
      {room && seat != null && <b className="ws-log-title">{displaySeat(seat,game.tableOrder)} 号位的牌局记录</b>}
      {rows.map(c => <RecordLine key={c.sequence} cue={c} game={game}/>)}
      {!rows.length && <small>{seat == null ? '等待开战' : '暂无该席行动'}</small>}
    </div>
    </>}
  </aside>
})

export function Journal({entries, game, viewer, close}: {
  entries:BattleCue[]; game:GameSnapshot; viewer:number; close:()=>void
}) {
  const [category, select] = useState('')
  const [seat, follow] = useState('')
  const [keyword, search] = useState('')
  const word = keyword.trim().toLocaleLowerCase()
  const rows = entries.filter(c => (!category || reportCategories[category].includes(c.kind)) &&
    (!seat || (seat === 'system' ? c.sourceSeat < 0 && !c.targetSeats.length :
      c.sourceSeat === Number(seat) || c.originSeat === Number(seat) || c.targetSeats.includes(Number(seat)))))
    .map(cue => {
      const {text,pip} = recordText(cue,game)
      return {cue,text:text + pip}
    })
    .filter(row => !word || row.text.toLocaleLowerCase().includes(word)).reverse()
  return <aside className="journal" aria-label="战报">
    <header className="bar"><h2>战报</h2><small role="status">{rows.length} / {entries.length}</small>
      <button className="icon" aria-label="关闭战报" onClick={close} autoFocus><X/></button>
    </header>
    <div className="log-filter">
      <select value={seat} onChange={e => follow(e.target.value)} aria-label="战报席位">
        <option value="">全部席位</option>
        {orderedPlayers(game).map(p => <option key={p.seat} value={p.seat}>
          {displaySeat(p.seat,game.tableOrder)} · {seatTitle(p,viewer,game.tableOrder)}{p.seat === viewer && '（我）'}
        </option>)}
        {game.wushuang && <option value="system">系统事件</option>}
      </select>
      <select value={category} onChange={e => select(e.target.value)} aria-label="战报类别">
        <option value="">全部类别</option>
        {Object.keys(reportCategories).map(c => <option key={c}>{c}</option>)}
      </select>
      <label><Search size={16}/><input type="search" placeholder="搜索战报" aria-label="搜索战报"
        value={keyword} onChange={e => search(e.target.value)}/></label>
    </div>
    <div className="log" tabIndex={0} aria-label="公开记录">
      {!entries.length ? <p>等待开战</p> : !rows.length ? <button className="secondary"
        onClick={() => {follow('');select('');search('')}}>无匹配记录，清除筛选</button> : null}
      {rows.map(({cue,text}) => <p key={cue.sequence} className={cue.kind}>
        <span>{cue.sequence}</span>{text}</p>)}
    </div>
    <small className="log-scope">仅显示本页收到的公开事件，最多保留 400 条。</small>
  </aside>
}
