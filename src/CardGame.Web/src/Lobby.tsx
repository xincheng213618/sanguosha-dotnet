import { useEffect, useState } from 'react'
import {
  ArrowRight, BookOpen, Castle, Check, ChevronRight, Copy, DoorOpen, Flag, GraduationCap, LibraryBig, Map, PenTool,
  LoaderCircle, LockKeyhole, PencilLine, Plus, RefreshCw, RotateCw, ScrollText, Shield, Swords, Users, UserRound, X,
} from 'lucide-react'
import type { LanMode, RoomSummary, RoomView } from './game/protocol'
import { api, ApiError } from './transport'
import { type RoomSession, setRoomLink } from './useRoom'
import { ErrorNote, Fullscreen, Modal, Settings, ModePicker } from './Controls'
import { Library, ProfilePanel, Rules } from './Library'
import { HistoryPanel } from './MatchStats'
import { Modes, Picker, tablePolicy } from './Modes'
import type { Profile } from './preferences'
import { numerals, portrait } from './art'

export type LobbyProps = { session: RoomSession; profile: Profile }

function creation(profile: Profile, name: string) {
  const { prefs } = profile
  return { name, playerName: prefs.name, modeId: 'identity:lan-' + (prefs.military ? 'military-' : '') + prefs.count }
}

export function Lobby({ session, profile, practice, duelLink }: LobbyProps & { practice: () => void; duelLink?: () => void }) {
  const { prefs } = profile
  const [modes, setModes] = useState<LanMode[]>([])
  const [panel, setPanel] = useState<'rules' | 'profile' | 'library' | 'rooms' | 'history' | 'modes' | null>(
    new URLSearchParams(location.search).has('room') ? 'rooms' : duelLink ? 'modes' : null)
  const [online, setOnline] = useState<boolean | null>(null)

  useEffect(() => {
    let active = true
    const refresh = () => {
      api.modes().then(modes => { if (active) { setOnline(modes.length > 0); setModes(modes) } })
        .catch(() => { if (active) setOnline(false) })
    }
    refresh()
    const timer = window.setInterval(refresh, 15000)
    return () => { active = false; clearInterval(timer) }
  }, [])

  function close() {
    if (panel === 'rooms') setRoomLink()
    if (panel === 'modes') duelLink?.()
    session.dismiss()
    setPanel(null)
  }
  return <main className="home">
    <div className="home-hero" aria-hidden="true"/>
    <header className="home-header bar">
      <button className="identity" onClick={() => setPanel('profile')} title="修改玩家资料">
        <img src={portrait(prefs.avatar, prefs.skins)} alt=""/>
        <span><b>{prefs.name}<PencilLine size={14}/></b>
          <small><i className={'signal ' + (online ? 'online' : '')}/>{online === null ? '连接中' : online ? '已连接' : '服务离线'}</small>
        </span>
      </button>
      <div className="tools">
        <button className="journey text-button" disabled={session.busy} onClick={() => { location.hash='shanhe' }}><Map/>山河图</button>
        <Settings profile={profile}/><Fullscreen/>
      </div>
    </header>
    <section className="home-entry">
      <div className="masthead">
        <div className="kicker">三 国 · 身 份 场</div>
        <h1>群雄逐鹿</h1>
      </div>
      <ModePicker profile={profile}/>
      <button className="primary hero-action" disabled={session.busy}
        onClick={() => { profile.update({}); void session.create(creation(profile, prefs.name + '的对局'), true) }}>
        {session.busy && panel !== 'rooms' ? <><LoaderCircle className="spin"/> 正在入场</> : <><Swords/> 快速开局 <ChevronRight/></>}
      </button>
      <div className="home-actions">
        <button className="secondary hero-action" disabled={session.busy || !modes.length} onClick={() => setPanel('modes')}>
          <Castle/> 玩法大厅 <ChevronRight/>
        </button>
        <button className="secondary hero-action" disabled={session.busy} onClick={() => setPanel('rooms')}>
          <Users/> 联机房间 <ChevronRight/>
        </button>
      </div>
    </section>
    <footer className="home-footer">
      <button onClick={() => { location.hash='tutorial' }} disabled={session.busy}><GraduationCap/>新手教学</button>
      <button onClick={practice} disabled={session.busy}><Shield/>演武场</button>
      <button disabled={session.busy} onClick={() => setPanel('library')}><LibraryBig/>武将图鉴</button>
      <button disabled={session.busy} onClick={() => { location.hash='custom' }}><PenTool/>自定义</button>
      <button onClick={() => setPanel('history')}><BookOpen/>对局战绩</button>
      <button onClick={() => setPanel('rules')}><ScrollText/>对局规则</button>
    </footer>
    {panel === 'profile' && <ProfilePanel profile={profile} close={close}/>}
    {panel === 'modes' && (online === null ? <Modal title="玩法大厅" close={close}><p>读取玩法中…</p></Modal>
      : <Modes {...{profile,session,modes,close}} initialMode={duelLink && 'wushuang:solo'} shanhe={() => { location.hash='shanhe' }}
      customize={() => { location.hash='custom' }}/>)}
    {panel === 'rooms' && <Rooms session={session} profile={profile} modes={modes} close={close}/>}
    {panel === 'library' && <Library profile={profile} close={close}/>}
    {panel === 'rules' && <Rules close={close}/>}
    {panel === 'history' && <HistoryPanel close={close}/>}
    {!panel && <ErrorNote text={session.error} dismiss={session.dismiss}/>}
  </main>
}

function Rooms({ session, profile, modes, close }: LobbyProps & { modes:LanMode[]; close: () => void }) {
  const [id, setId] = useState(() => new URLSearchParams(location.search).get('room')?.match(/^\d{6}$/)?.[0] ?? '')
  const [create, setCreate] = useState(false)
  const [name, setName] = useState(profile.prefs.name + '的房间')
  const [nickname, setNickname] = useState(profile.prefs.name)
  const [modeId, setModeId] = useState('')
  const selected = modes.find(m => m.id === modeId && m.multiplayer)
  const [deckId, setDeckId] = useState<string>()
  const [teamId, setTeamId] = useState<string>()
  const team = selected?.humanSeatSlots ? teamId ?? selected.teamChoices?.[0]?.id : undefined
  const [filter, setFilter] = useState('')
  const [rooms, setRooms] = useState<RoomSummary[]>([])
  const results = rooms.filter(r=>(r.name+' '+r.modeName+' '+r.id).includes(filter.trim()))
  const [error, setError] = useState('')
  const [refresh, reload] = useState(0)
  const [loading, setLoading] = useState(true)
  useEffect(() => {
    let active = true
    let timer = 0
    async function search() {
      try {
        const data = await api.rooms()
        if (active) { setRooms(data.filter(r => r.phase === 'Waiting')); setError('') }
      } catch (e) {
        if (active) setError(e instanceof ApiError ? e.message : '房间列表暂时不可用，请刷新重试。')
      } finally {
        if (active) { setLoading(false); timer = window.setTimeout(search, 4000) }
      }
    }
    void search()
    return () => { active = false; clearTimeout(timer) }
  }, [refresh])
  const blocked = session.busy || !nickname.trim()
  function join(room: string) {
    if (blocked || !/^\d{6}$/.test(room)) return
    profile.update({ name: nickname.trim() })
    void session.join(room, nickname.trim())
  }
  return <Modal title={create ? '创建房间' : '联机房间'} size="rooms" close={close}>
    <label className="field">对局昵称<input autoComplete="off" maxLength={16} value={nickname} onChange={e => setNickname(e.target.value)}/></label>
    {create ? <>
      <label className="field">房间名称<input autoComplete="off" maxLength={30} value={name} onChange={e => setName(e.target.value)}/></label>
      <Picker title="联机玩法" value={modeId} change={id => { setModeId(id); setDeckId(undefined); setTeamId(undefined) }}
        auto="经典身份 · 初代将池" options={modes.filter(m => m.multiplayer && m.groupId !== 'quick')}/>
      {selected ? <div className="room-options">
        <Picker title="牌堆" options={selected.deckChoices} value={deckId ?? selected.deckId} change={setDeckId}/>
        {selected.humanSeatSlots && <Picker title="玩家阵营" options={selected.teamChoices} value={team} change={setTeamId}/>}
        <small>{selected.playerCount} 人场 · {tablePolicy(selected)}</small>
      </div> : <ModePicker profile={profile}/>}
      <div className="row">
        <button className="secondary" onClick={() => { setCreate(false); session.dismiss() }}>返回</button>
        <button className="primary grow" disabled={blocked || !name.trim()} onClick={() => {
          profile.update({ name: nickname.trim() })
          void session.create(selected ? {name:name.trim(),playerName:nickname.trim(),modeId:selected.id,deckId:deckId ?? selected.deckId,humanTeamId:team}
            : { ...creation(profile, name.trim()), playerName: nickname.trim() })
        }}>确认创建</button>
      </div>
    </> : <>
      <form className="row" onSubmit={event => { event.preventDefault(); join(id) }}>
        <input aria-label="房间号" inputMode="numeric" placeholder="输入 6 位房间号" maxLength={6} value={id}
          onChange={e => setId(e.target.value.replace(/\D/g, ''))}/>
        <button className="secondary" disabled={blocked || id.length !== 6}>加入</button>
      </form>
      <div className="bar"><h3>等待开局 · {rooms.length}</h3><button aria-label="刷新房间" className="icon" onClick={() => { setLoading(true); reload(refresh + 1) }}><RefreshCw className={loading ? 'spin' : ''}/></button></div>
      {rooms.length>0 && <input value={filter} type="search" aria-label="筛选房间" placeholder="搜索房间、玩法或房间号"
        onChange={e=>setFilter(e.target.value)}/>}
      <div className="rooms-list">
        {error || (!results.length && <div className="empty"><Flag/>{loading ? '正在查找房间' : rooms.length ? '没有匹配的房间' : '暂无等待中的房间'}</div>)}
        {results.map(r => {
          const free = r.capacity - r.humans - r.ai
          return <button key={r.id} onClick={() => join(r.id)} disabled={blocked || !free}>
            <span><b>{r.name}</b><small>{r.modeName}　{r.id}</small></span>
            <span>{free ? '余 '+free+' 席' : '已满'}<ArrowRight size={18}/></span>
          </button>
        })}
      </div>
      <button className="primary wide" disabled={blocked} onClick={() => { setName(nickname.trim() + '的房间'); setCreate(true); session.dismiss() }}>
        <Plus size={20}/> 创建房间
      </button>
    </>}
    {session.error && <p className="problem" role="alert">{session.error}</p>}
  </Modal>
}

export function LinkBadge({ status }: { status: RoomSession['status'] }) {
  return <span className="link-badge"><i className={'signal ' + (status === 'live' || status === 'polling' ? 'online' : '')}/>
    {{ connecting: '重连中', live: '在线', offline: '网络中断，正在重连', polling: '轮询中' }[status]}</span>
}

export function DisconnectedSeats({ session, view }: {session: RoomSession; view: RoomView}) {
  const [open, setOpen] = useState(false)
  const offline = view.seats.filter(s => s.canRelease && s.seat !== view.viewerSeat)
  const playing = view.room.phase === 'Playing'
  if (!offline.length || !(playing || view.room.phase === 'Waiting')) return null
  return <>
    <button className="text-button offline-players" onClick={() => setOpen(true)}>离线 {offline.length}</button>
    {open && <Modal title="处理离线座位" close={() => setOpen(false)}>
      <p>{playing ? '离线已超过两分钟。交由 AI 接管后，该玩家将无法回到本局。' :
        '离线已超过两分钟。释放座位后，该玩家需要重新加入。'}</p>
      {offline.map(s => <div key={s.seat} className="setting">
        <span>{s.seat + 1} 号位 · {s.name}</span>
        <button className="secondary" disabled={session.busy} onClick={() => {
          void session.edit('seat:release',s.seat)
          setOpen(false)
        }}>{playing ? '交给 AI' : '释放座位'}</button>
      </div>)}
    </Modal>}
  </>
}

function Invite({ id }: { id: string }) {
  const [copied, setCopied] = useState('')
  async function copy() {
    const link = location.origin + '/?room=' + id
    try {
      await navigator.clipboard.writeText(link)
      setCopied('已复制邀请链接')
      window.setTimeout(() => setCopied(''), 2700)
    } catch { window.prompt('复制房间邀请链接', link) }
  }
  return <button className="secondary" onClick={copy}><Copy size={17}/>{copied || '邀请好友'}</button>
}

export function WaitingRoom({ session, profile, view }: LobbyProps & { view: RoomView }) {
  const me = view.seats[view.viewerSeat]
  const ready = view.seats.every(s => s.ready)
  const isHost = view.isHost
  const empty = view.seats.some(s => s.kind === 'Empty')
  const playerSeats = view.seats.filter(s=>!s.fixedAi).length
  const teamName = view.room.humanTeamId && view.room.teamNames?.[view.room.humanTeamId]
  const busy = session.busy || session.status === 'offline'
  const [rules, setRules] = useState(false)
  return <main className="waiting">
    <header className="bar game-nav">
      <button className="text-button" onClick={session.leave} disabled={busy}><DoorOpen/> 退出房间</button>
      <div className="tools"><DisconnectedSeats session={session} view={view}/><LinkBadge status={session.status}/><button className="icon" onClick={() => setRules(true)} aria-label="规则"><BookOpen/></button>
        <Settings profile={profile}/><Fullscreen/></div>
    </header>
    <section className="room-content">
      <div className="kicker">{view.room.modeName}{teamName && ' · '+teamName}</div>
      {view.room.modeId.startsWith('activity:guandu-') && <p className="waiting-tip">联机随机分配阵营和职责，牌堆耗尽且两位主帅都存活时平局。</p>}
      {view.room.modeId.startsWith('activity:wenhe-') && <p className="waiting-tip">联机全员以夺魁为志向。</p>}
      <h1>{view.room.name}</h1>
      <div className="room-code">房间号 <b>{view.room.id}</b><Invite id={view.room.id}/></div>
      <div className={'seat-grid seats-' + view.seats.length}>
        {view.seats.map(s => <div className={'room-seat ' + s.kind + (s.fixedAi ? ' fixed' : '')} key={s.seat}
          data-role={s.fixedAi ? s.name.split(' ')[0] : undefined}>
          <span className="seat-num">{numerals[s.seat]}</span>
          {s.kind === 'Empty' ? <>
            {isHost ? <button className="seat-add" disabled={busy} aria-label={'添加 AI 到 ' + (s.seat + 1) + ' 号位'}
              onClick={() => session.edit('ai:add', s.seat)}><Plus/>添加 AI</button>
              : <span className="seat-add"><UserRound/>等待加入</span>}
          </> : <>
            {isHost && s.kind === 'Ai' && !s.fixedAi && <button className="icon remove-ai" disabled={busy} aria-label={'移除 AI ' + (s.seat + 1)} onClick={() => session.edit('ai:remove',s.seat)}><X/></button>}
            {s.kind === 'Ai' ? <span className="bot-emblem">{!s.fixedAi ? <Shield/> : s.name.startsWith('器械') ? <Castle/> :
              s.name.startsWith('英灵') || s.name.startsWith('对手') ? <Swords/> : <Flag/>}</span> :
              s.seat === view.viewerSeat ? <img src={portrait(profile.prefs.avatar, profile.prefs.skins)} alt=""/> :
              <span className="bot-emblem"><UserRound/></span>}
            <b>{s.name}{s.seat === view.viewerSeat && ' (我)'}</b>
            {s.fixedAi ? <span className="fixed-label"><LockKeyhole size={13}/>固定角色</span> :
              <span className={s.ready ? 'ready' : ''}>{s.ready && <Check size={15}/>}{s.isHost ? '房主' : s.kind === 'Ai' ? '电脑' : s.ready ? '已准备' : '未准备'}</span>}
          </>}
        </div>)}
      </div>
      <div className="room-start">
        {isHost ? <>
          <button disabled={!empty || busy} className="secondary" onClick={() => session.edit('ai:fill')}><Plus size={16}/>补齐 AI</button>
          <button className="primary" disabled={!ready || busy} onClick={() => session.edit('start')}>
            {session.busy && <LoaderCircle className="spin"/>}开始对局</button>
        </> : <button className={me.ready ? 'secondary' : 'primary'} disabled={busy} onClick={() => session.edit('ready', undefined, !me.ready)}>
          {me.ready ? <><RotateCw size={17}/> 取消准备</> : '准备'}</button>}
      </div>
      <p className="waiting-tip">{empty && playerSeats < view.seats.length ? '最多 '+playerSeats+' 人同队出战，可邀请好友或用 AI 补齐空位。' :
        empty ? '邀请同一服务器的玩家加入，房主也可以用 AI 补齐空位。' :
        !ready ? '等待所有玩家准备' : '全员就绪，等待房主开局'}</p>
    </section>
    {rules && <Rules close={() => setRules(false)} modeId={view.room.modeId} view={view}/>}
    <ErrorNote text={session.error} dismiss={session.dismiss}/>
  </main>
}
