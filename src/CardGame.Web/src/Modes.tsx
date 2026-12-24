import { useEffect, useState } from 'react'
import { ArrowRight, Castle, Check, ChevronRight, Flag, Layers, LoaderCircle, Map as MapIcon, Shield, Swords, Users } from 'lucide-react'
import { Modal } from './Controls'
import { api } from './transport'
import { portrait, roles } from './art'
import type { LobbyProps } from './Lobby'
import type { CreateRoomRequest, LanMode, ModeChoice } from './game/protocol'
import './modes.css'

const categories = [
  ['identity','身份',Flag],['national','国战',Shield],['team','协作',Users],['activity','活动场',Castle],
  ['wushuang','单骑无双',Swords],['shanhe','山河图',MapIcon],
] as const

const illustrations: Record<string,string> = {
  quick:'classic:zhao-yun',classic:'classic:cao-cao',boundary:'boundary:guan-yu',
  national:'classic:zhou-yu',team:'classic:liu-bei',jiange:'classic:zhuge-liang',ghost:'classic:zhang-jiao',
  hulao:'classic:lu-bu',nian:'classic:sun-shangxiang',hell:'classic:sima-yi',shenwu:'shen-guan-yu',
  wenhe:'classic:jia-xu', 'dragon-boat':'classic:sun-quan', guandu:'classic:yuan-shao', wushuang:'boundary:lu-bu',
}
const rolesList = Object.entries(roles).filter(([id]) => ['Lord','Loyalist','Rebel','Renegade'].includes(id))
  .map(([id,name]) => ({id,name}))

function restoreMode(modes: LanMode[]) {
  let id = ''
  try { id = localStorage.getItem('card.mode') ?? '' } catch { /* browser private mode */ }
  return modes.find(mode => mode.id === id) ?? modes.find(mode => mode.id === 'identity:classic-8') ?? modes[0]
}

export function Modes({ modes, session, profile, close, shanhe, customize, initialMode }: LobbyProps & {
  modes: LanMode[]; close: () => void; shanhe: () => void; customize: () => void; initialMode?: string
}) {
  const [selection, select] = useState(() => initialMode ?? restoreMode(modes)?.id)
  const mode = modes.find(m => m.id === selection) ?? restoreMode(modes)
  if (!mode) return <Modal title="玩法大厅" close={close}><p>暂时无法读取玩法列表，请检查游戏服务。</p></Modal>
  const choices = modes.filter(m => m.category === mode.category)
  const groups = choices.filter((m,i) => choices.findIndex(item => item.groupId === m.groupId) === i)
  function pick(next: LanMode) {
    session.dismiss()
    select(next.id)
    try { localStorage.setItem('card.mode',next.id) } catch { /* optional preference */ }
  }
  const duel = mode.category === 'wushuang'
  return <Modal title="玩法大厅" close={close} size={duel ? 'mode-panel ws-mode' : 'mode-panel'}>
    <nav className="mode-tabs" aria-label="玩法类型">{categories.map(([id,label,Icon]) =>
      <button key={id} aria-pressed={id === mode.category} onClick={() => {
        if (id === 'shanhe') shanhe()
        else { const next = modes.find(m => id === 'identity' ? m.id === 'identity:classic-8' : m.category === id); if (next) pick(next) }
      }}><Icon size={18}/>{label}</button>)}</nav>
    <div className={'mode-menu' + (groups.length === 1 ? ' solo' : '')}>
      {groups.length > 1 && <div className="mode-groups">
        {groups.map(group => <button key={group.groupId} onClick={() => pick(group)} aria-pressed={group.groupId === mode.groupId}>
          <img src={portrait(illustrations[group.groupId] ?? '',profile.prefs.skins)} alt=""/>
          {group.groupName}<ChevronRight size={17}/></button>)}
      </div>}
      <section className="mode-detail">
        <img className="mode-art" src={portrait(illustrations[mode.groupId] ?? '',profile.prefs.skins)} alt=""/>
        <div className="mode-options">
          <div className="mode-meta">{mode.playerCount} 人场　·　{mode.humanSeatSlots
            ? '最多 ' + mode.humanSeatSlots.length + ' 人联手' : mode.multiplayer ? '可开联机房间' : '单人挑战'}</div>
          <h2>{mode.groupName}</h2>
          <p>{mode.description}</p>
          {duel ? <div className="ws-mode-facts">
            <span>初始战法 <b>三选一</b></span>
            <span><img alt="" src="/art/Wushuang/roguelike1v1_hufu_icon.png"/>购买 <b>20 秒</b></span>
          </div> : <div className="mode-variants">
            {choices.filter(m => m.groupId === mode.groupId).map(option =>
              <button key={option.id} aria-pressed={mode.id === option.id} onClick={() => pick(option)}>{option.name}</button>)}
          </div>}
          <Setup key={mode.id} {...{mode,profile,session,customize}}/>
        </div>
      </section>
    </div>
  </Modal>
}

export function Picker({ title, options, value, change, auto }: {
  title:string; options?:ModeChoice[]; value?:string; change:(id:string) => void; auto?:string
}) {
  if (!options?.length) return null
  return <label className="option-pick"><span>{title}</span>
    <select aria-label={title} value={value ?? ''} onChange={e => change(e.target.value)}>
      {auto && <option value="">{auto}</option>}
      {options.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}
    </select>
  </label>
}

export function Tick({ label, value, change }: {label:string; value:boolean; change:(value:boolean) => void}) {
  return <button type="button" role="checkbox" aria-checked={value} onClick={() => change(!value)} className="option-tick">
    <span>{value && <Check size={13}/>}</span>{label}</button>
}

export function tablePolicy(mode:LanMode) {
  if (mode.humanSeatSlots)
    return '最多 ' + mode.humanSeatSlots.length + ' 位玩家同队。固定角色由系统控制，空位可补 AI。'
  if (mode.groupId==='guandu') return '联机随机分配阵营和职责。牌堆耗尽时，双方主帅都存活则平局。'
  if (mode.groupId==='wenhe') return '联机全员以夺魁为志向。指定志向只在单人对局生效。'
  if (mode.category==='wushuang') return '单人挑战 AI 可自选武将。联机房按席位选将，可补 AI。'
  return '联机由系统分配' + (mode.category==='identity' ? '身份' : '阵营') + '，使用公共将池和默认起手规则。'
}

function Setup({mode,profile,session,customize}: LobbyProps & {mode:LanMode; customize:()=>void}) {
  const [deck, setDeck] = useState(mode.deckId)
  const [role,setRole] = useState('')
  const [team,setTeam] = useState(mode.humanSeatSlots ? mode.teamChoices?.[0]?.id ?? '' : '')
  const [post,setPost] = useState('')
  const [aspiration,setAspiration] = useState('')
  const [confirm,setConfirm] = useState(mode.category === 'wushuang')
  const [discard,setDiscard] = useState(true)
  const [custom,setCustom] = useState(false)
  const { name } = profile.prefs
  const isIdentity = mode.category === 'identity'
  const canCustomize = mode.groupId === 'classic' || mode.groupId === 'boundary'
  useEffect(() => {
    // Start loading only the chosen ruleset while the player configures it.
    // Merely opening the app or paging through modes should stay lightweight.
    const id = window.setTimeout(() => {
      if (!document.hidden) void api.modeCards(mode.id,deck).catch(() => {})
    }, 400)
    return () => window.clearTimeout(id)
  },[mode.id,deck])
  function start(multiplayer: boolean) {
    profile.update({})
    const body: CreateRoomRequest = {playerName:name, name:name + '的' + mode.groupName, modeId:mode.id,
      deckId:deck, manualDiscard:discard}
    if (multiplayer && mode.humanSeatSlots) {
      body.humanTeamId = team || mode.teamChoices?.[0]?.id
    } else if (!multiplayer) {
      if (role) body.humanRole = role as CreateRoomRequest['humanRole']
      if (team) body.humanTeamId = team
      if (post) body.humanGuanduRole = post
      if (aspiration) body.wenheAspirationRank = Number(aspiration)
      body.confirmOpeningHand = confirm
      body.useCustomGenerals = custom
    }
    void session.create(body,!multiplayer)
  }
  return <>
    <div className="mode-controls">
      <Picker title="牌堆" options={mode.deckChoices} value={deck} change={setDeck}/>
      {isIdentity && <Picker title="身份" options={rolesList} value={role} change={setRole} auto="随机"/>}
      {mode.teamChoices && mode.teamChoices.length > 1 &&
        <Picker title="阵营" options={mode.teamChoices} value={team} change={setTeam} auto={mode.humanSeatSlots ? undefined : '随机'}/>}
      <Picker title="职责" options={mode.guanduRoleChoices} value={post} change={setPost} auto="默认部将"/>
      <Picker title="志向" options={mode.aspirationRanks?.map(n => ({id:String(n),name:n===1?'夺魁':'前 '+n+' 名'}))}
        value={aspiration} change={setAspiration} auto="默认"/>
    </div>
    <div className="mode-switches">
      <Tick label="手动弃牌" value={discard} change={setDiscard}/>
      <Tick label={mode.category === 'wushuang' ? '手气卡（单人）' : '确认起手牌'} value={confirm} change={setConfirm}/>
      {canCustomize && <>
        <Tick label="加入自定义武将" value={custom} change={setCustom}/>
        <button className="text-button" onClick={customize}><Layers size={15}/>编辑武将</button>
      </>}
    </div>
    {mode.multiplayer && <small>{tablePolicy(mode)}</small>}
    {session.error && <p role="alert" className="problem">{session.error}</p>}
    <div className="mode-launch">
      <button className="primary" disabled={session.busy} onClick={() => start(false)}>
        {session.busy ? <LoaderCircle className="spin"/> : <Swords size={19}/>}开始对局<ArrowRight size={17}/>
      </button>
      {mode.multiplayer && <button className="secondary" disabled={session.busy} onClick={() => start(true)}>
        <Users size={17}/>创建联机房</button>}
    </div>
  </>
}
