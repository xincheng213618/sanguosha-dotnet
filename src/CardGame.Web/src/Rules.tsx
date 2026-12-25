import { useEffect, useState } from 'react'
import { BookOpen, Keyboard, Layers, MousePointer2 } from 'lucide-react'
import { Modal } from './Controls'
import { CardFace } from './CardFace'
import { HistoryPanel } from './MatchStats'
import { api } from './transport'
import { cardIndex, roles, rolesInfo } from './art'
import type { LanMode, RoomView } from './game/protocol'

const steps = [
  ['选将与开局','阅读武将技能，选择符合当前阵营或模式要求的武将。双将或国战需先后选择两名武将。选择确认起手牌后，可以在开局时按提示换牌。'],
  ['回合顺序','通常依次经过准备、判定、摸牌、出牌、弃牌和结束阶段。技能和部分活动规则会改变阶段顺序或跳过阶段。'],
  ['用牌与响应','点击亮起的牌，再选择目标，也可以将手牌拖向对应武将。点确认才会提交。需要响应时，选择牌或触发技能，再确认。'],
  ['操作时间','单人打 AI 时，出牌和响应不限时。两名及以上真人在场时，每次操作有 20 秒。超时会结束出牌或放弃可选响应，必须选择时由系统代选。商店和整局时限按玩法执行。'],
  ['距离与目标','座次以牌桌顺序计算。武器影响攻击范围，坐骑影响距离。受技能影响时以牌桌上实际亮起的目标为准。'],
  ['退出与继续','刷新当前标签页可恢复保留中的座位。主动离开会释放席位，其他玩家还在时由 AI 接手。普通对局结束后只保留本机战绩。山河图可在地图或关卡之间继续。'],
]
const timing:Record<string,string> = {
  Slash:'出牌阶段进攻，也可在决斗或南蛮入侵中响应。',
  Dodge:'受到杀或万箭齐发时响应。', Nullification:'在锦囊的响应窗口使用。',
  Peach:'出牌阶段回复自己，或在濒死时救援。', Alcohol:'出牌阶段使用或在自己濒死时自救。',
  Dismantlement:'选择一名其他角色，再选一张手牌、装备或判定区的牌弃置。',
  Snatch:'选择距离为 1 的其他角色，再获得其手牌、装备或判定区的一张牌。',
}
const keys = [
  ['1 – 9','选择手牌或对应选项'],['Enter','确认当前操作'],['Esc','撤销选择或关闭弹窗'],
  ['Ctrl + Enter','结束出牌'],['Ctrl + M','切换战斗音效'],['F1','对局规则'],
  ['Ctrl + F','定位当前可用的搜索框'],['F5','重新连接当前房间'],
]

function Objective({mode}: {mode?:LanMode}) {
  return <div className="rules">
    {mode && <><h3>{mode.name} · {mode.playerCount} 人</h3><p>{mode.description}</p></>}
    {(!mode || mode.category==='identity') && <>
      <h3>身份场</h3>
      <p>八人局为一主、二忠、四反、一内。五人局为一主、一忠、二反、一内。主公率先行动，其他身份在阵亡后公开。</p>
      {Object.keys(rolesInfo).map(role=><div key={role}><b>{roles[role]}</b>{rolesInfo[role]}</div>)}
      <p>标准牌堆有 108 张，军争牌堆有 160 张，包含火杀、雷杀、铁索连环等牌。</p>
    </>}
    {mode?.category==='team' && <p>青、赤两队各两人，击败另一队的两名成员即可获胜。先手首轮少摸一张，没有身份场的击杀奖惩。按公开队伍判断敌友，队友手牌保密。</p>}
    {mode?.category==='national' && <p>主副将暗置时，其他人看不到尚未明置的身份和技能。按提示决定是否明置，注意野心家独立获胜。</p>}
    {mode?.category==='wushuang' && <>
      <h3>开局与胜负</h3>
      <p>随机决定先手，先手起手 4 张，后手 5 张。双方各有 15 秒从三项初始战法中免费选一项，超时取第一项。击败对方即获胜。15 分钟到时比较当前体力，体力相同则平局。</p>
      <h3>虎符商店</h3>
      <p>每个自然回合开始时双方各得 1 枚虎符，每轮开始另得 1 枚。点击牌桌左下角的虎符可预览商品。自然回合结束后双方依次购买，每人 20 秒。收起商店和查看说明时继续计时。</p>
      <p>锁定后整页保留到下次，已购商品不会补货。刷新优先使用免费次数，之后每次消耗 1 枚虎符。购买的装备立即装备，离开装备区时销毁。</p>
      <p>战法不占技能槽。初始有两个额外技能槽，满槽时先选要替换的技能。持有【一忘皆空】还可选择符合条件的武将初始技能。</p>
    </>}
    {mode?.category==='activity' && <p>活动场将池、牌堆与胜利条件各不相同。局内的战况面板会展示本局的特殊状态、阵营或名次。</p>}
    {mode?.groupId==='guandu' && <p>保护己方主帅，击败对方主帅。牌堆耗尽而双方主帅都存活时，单人场玩家一方失败，联机房双方平局。联机时两位主帅同时阵亡也算平局。</p>}
    {mode?.groupId==='wenhe' && <p>单人场可以选择名次目标，联机房每位玩家都以夺魁为目标。</p>}
    {steps.map(([title,body])=><section key={title}><h3>{title}</h3><p>{body}</p></section>)}
  </div>
}

function Hint({ view }:{view:RoomView}) {
  const game=view.game, prompt=game?.pendingDecision
  const player=game?.players.find(p=>p.seat===view.viewerSeat)
  const offered = view.actions
  return <div className="rules">
    <h3>{prompt?.prompt || (game?'等待其他角色行动':'等待房间开始')}</h3>
    <p>{prompt?.requiredCardCount ? '需要选择 '+prompt.requiredCardCount+' 张牌。' : ''}
      {prompt?.validTargetSeats?.length ? '可点击桌面上高亮的武将来选择目标。' : ''}
      {offered.length ? '当前可选操作 '+offered.length+' 项。':'当前无须你提交操作。'}</p>
    {offered.length>0 && <div className="action-overview">
      {Array.from(new Set(offered.map(a=>a.general?.name ?? a.label))).slice(0,24).map(line=><span key={line}>{line}</span>)}
    </div>}
    {player && <><h3>{player.generalName} · 手牌</h3>
      {player.hand.map(c=><p key={c.id}><b>{c.displayName}</b>{cardIndex.get(c.kind)?.description}</p>)}
      <h3>武将技能</h3>{player.skills?.map(s=><p key={s.id}><b>{s.name}</b>{s.description}</p>)}
    </>}
  </div>
}

export function CardBook({modeId,deckId}:{modeId?:string;deckId?:string|null}) {
  const [q,search]=useState('')
  const [category,setCategory]=useState('')
  const [pool,setPool]=useState<Set<string>>()
  const [onlyMode,restrict]=useState(!!modeId)
  useEffect(()=>{
    if(!modeId) return
    let active=true
    void api.modeCards(modeId,deckId).then(cards=>{if(active) setPool(new Set(cards.map(c=>c.kind)))})
      .catch(()=>{if(active) restrict(false)})
    return ()=>{active=false}
  },[modeId,deckId])
  const cards=Array.from(cardIndex.values())
  const categories=Array.from(new Set(cards.map(c=>c.categoryName)))
  const text=q.trim().toLowerCase()
  const list=cards.filter(c=>(!onlyMode||!pool||pool.has(c.kind))&&(!category||c.categoryName===category)&&
    (!text || (c.description+c.displayName+(c.slot??'')+c.kind).toLowerCase().includes(text)))
  return <section className="card-book">
    <div className="book-filter">
      <input type="search" aria-label="搜索卡牌" placeholder="牌名、装备栏或说明" value={q} onChange={e=>search(e.target.value)}/>
      <select aria-label="卡牌类别" value={category} onChange={e=>setCategory(e.target.value)}>
        <option value="">全部类别</option>{categories.map(name=><option key={name}>{name}</option>)}
      </select>
      {pool && <button className="text-button" onClick={()=>restrict(!onlyMode)}>{onlyMode?'查看全部':'只看本局牌堆'}</button>}
      <small>{list.length} 种</small>
    </div>
    <div className="card-glossary">{list.map(c=><article key={c.kind}>
      <CardFace kind={c.kind} label={c.displayName}/>
      <div><h3>{c.displayName}<small>{c.slot ?? c.categoryName}{c.range?' · 范围 '+c.range:''}</small></h3>
        {c.kind==='XingtianAxe' && <small>神武再世</small>}{c.kind==='ShanheXingtianAxe' && <small>山河图</small>}
        <p>{c.description}</p>
        <small>{timing[c.kind] ?? (c.kind.endsWith('Slash') ? timing.Slash : c.slot ? '出牌阶段装备到对应栏位。' : '')}</small>
      </div>
    </article>)}</div>
  </section>
}

export function Rules({ close,modeId,view }: { close:()=>void;modeId?:string;view?:RoomView }) {
  const [tab,select]=useState(view?.game?'now':'basics')
  const [history,showHistory]=useState(false)
  const [modes,setModes]=useState<LanMode[]>([])
  const [focus,setFocus]=useState(modeId ?? '')
  useEffect(()=>{void api.modes().then(setModes).catch(()=>{})},[])
  const mode=modes.find(m=>m.id===focus)
  const tabs=[['now','当前操作',MousePointer2],['basics','阵营与回合',BookOpen],['cards','卡牌图鉴',Layers],['keys','操作与存档',Keyboard]] as const
  return <Modal title="对局规则" close={close} size="large handbook">
    <nav className="guide-tabs">{tabs.filter(([k])=>k!=='now'||view?.game).map(([id,label,Icon])=>
      <button key={id} aria-pressed={id===tab} onClick={()=>select(id)}><Icon size={16}/>{label}</button>)}</nav>
    {tab==='now' && view && <Hint view={view}/>}
    {tab==='now' && view && <footer className="training-link">
      <small>本局留在当前标签页，联机与限时活动会继续计时。</small>
      <button className="secondary" onClick={()=>showHistory(true)}>对局战绩</button>
      <a href="/#tutorial" target="_blank" rel="noopener noreferrer">新窗口练习基础操作 ↗</a>
    </footer>}
    {history && <HistoryPanel close={()=>showHistory(false)}/>}
    {tab==='basics' && <>
      <select aria-label="查看玩法" value={focus} onChange={e=>setFocus(e.target.value)}>
        <option value="">通用规则</option>{modes.map(m=><option key={m.id} value={m.id}>{m.name}</option>)}
      </select>
      <Objective mode={mode}/></>}
    {tab==='cards' && <CardBook modeId={modes.find(m=>m.id===modeId)?.id} deckId={view?.room.deckId}/>}
    {tab==='keys' && <div className="rules"><div className="keys-grid">{keys.map(([key,desc])=>
      <section key={key}><kbd>{key}</kbd><span>{desc}</span></section>)}</div>
      <h3>{steps[4][0]}</h3><p>{steps[4][1]}</p>
      <p>山河图、自定义武将使用当前浏览器的玩家身份。换设备或清除浏览器数据前，请先从相应页面导出需要保留的记录。</p>
    </div>}
  </Modal>
}
