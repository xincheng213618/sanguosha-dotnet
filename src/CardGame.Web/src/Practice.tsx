import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { ArrowLeft, ArrowRight, Pause, Play, RotateCcw, Volume2, VolumeX } from 'lucide-react'
import type { BattleCue, CardSnapshot, PlayerSnapshot } from './game/protocol'
import { impact, type VisibleTable } from './game/visible'
import type { Profile } from './preferences'
import { useDirector } from './useEffects'
import { useBattleSounds } from './useBattleSounds'
import { Fullscreen } from './Controls'
import { Table } from './Table'

const roster = [
  ['guan-yu','关羽','武圣'], ['zhou-yu','周瑜','英姿'], ['diao-chan','貂蝉','离间'], ['zhao-yun','赵云','龙胆'],
  ['cao-cao','曹操','奸雄'], ['sun-shangxiang','孙尚香','结姻'], ['lu-bu','吕布','无双'], ['zhuge-liang','诸葛亮','观星'],
]
const effects = ['出牌','普通杀','火杀','雷杀','闪','桃','技能','阵亡'] as const
const tricks = ['万箭齐发','铁索连环','火攻','无懈可击','桃园结义','南蛮入侵','五谷丰登','顺手牵羊','过河拆桥','判定'] as const
type Effect = typeof effects[number] | typeof tricks[number]
const cards: CardSnapshot[] = [
  { id:1, kind:'Slash', suit:'Spade', rank:7, rankText:'7', displayName:'杀' },
  { id:2, kind:'FireSlash', suit:'Heart', rank:10, rankText:'10', displayName:'火杀' },
  { id:3, kind:'ThunderSlash', suit:'Club', rank:5, rankText:'5', displayName:'雷杀' },
  { id:4, kind:'Dodge', suit:'Diamond', rank:11, rankText:'J', displayName:'闪' },
  { id:5, kind:'Peach', suit:'Heart', rank:6, rankText:'6', displayName:'桃' },
  { id:6, kind:'DrawTwo', suit:'Heart', rank:8, rankText:'8', displayName:'无中生有' },
]
const trickCards: CardSnapshot[] = [
  { id:7, kind:'ArrowBarrage', suit:'Heart', rank:1, rankText:'A', displayName:'万箭齐发' },
  { id:8, kind:'IronChain', suit:'Club', rank:10, rankText:'10', displayName:'铁索连环' },
  { id:9, kind:'FireAttack', suit:'Heart', rank:2, rankText:'2', displayName:'火攻' },
  { id:10, kind:'Nullification', suit:'Spade', rank:11, rankText:'J', displayName:'无懈可击' },
  { id:11, kind:'PeachGarden', suit:'Heart', rank:1, rankText:'A', displayName:'桃园结义' },
  { id:12, kind:'BarbarianAssault', suit:'Club', rank:7, rankText:'7', displayName:'南蛮入侵' },
  { id:13, kind:'FiveGrains', suit:'Heart', rank:4, rankText:'4', displayName:'五谷丰登' },
  { id:14, kind:'Snatch', suit:'Spade', rank:3, rankText:'3', displayName:'顺手牵羊' },
  { id:15, kind:'Dismantlement', suit:'Club', rank:12, rankText:'Q', displayName:'过河拆桥' },
]

function scene(effect: Effect, source: number, target: number) {
  const trick = trickCards.find(c => c.displayName === effect)
  const showTransfers = effect === '五谷丰登' || effect === '顺手牵羊' || effect === '过河拆桥'
  const hand = showTransfers ? trickCards.slice(-6) : trick || effect === '判定' ? trickCards.slice(0,6) : cards
  const players = roster.map(([id,name,skill],seat): PlayerSnapshot => ({
    seat, name: skill, isHuman: seat === 0, role: seat === 4 ? 'Lord' : seat === 0 ? 'Rebel' : null,
    isRoleRevealed: seat === 4, generalId: 'classic:' + id, generalName: name, portraitKey: id, isGeneralPublic: true,
    hp: seat === target ? effect === '阵亡' ? 1 : 3 : 4, maxHp: 4, isAlive: true,
    hasAlcoholEffect: false, isChained: false, handCount: seat === 0 ? hand.length : 4, hand: seat === 0 ? hand : [],
    equipment: [], judgment: [],
  }))
  const initial: VisibleTable = { players, log: [], current: source, viewer:0 }
  const cues: BattleCue[] = []
  function issue(kind: string, actor: number, label: string, details: Partial<BattleCue> = {}) {
    cues.push({kind, actorName: players[actor]?.generalName ?? '', label, nature:'Normal', revision:1, sequence:cues.length+1,
      sourceSeat:actor, targetSeats:[target], ...details})
  }
  const nature = effect === '火杀' ? 'Fire' : effect === '雷杀' ? 'Thunder' : 'Normal'
  if (trick) {
    const all = players.map(p => p.seat)
    const targetSeats = effect === '桃园结义' || effect === '五谷丰登' ? all :
      effect === '万箭齐发' || effect === '南蛮入侵' ? all.filter(id => id !== source) :
      effect === '铁索连环' ? [target,(target + 1) % all.length] : [target]
    issue(effect === '无懈可击' ? 'Response' : 'Card',source,effect,{cardKind:trick.kind,publicCard:trick,targetSeats})
    if (effect === '五谷丰登') {
      const pool = [...cards, trickCards[0], trickCards[1]]
      issue('PublicReveal', -1, effect, { targetSeats:[], harvest:{stage:'Open', key:1, cards:pool} })
      for (const [i, slot] of [4,2,5,3,0,6,7,1].entries()) {
        issue('CardTransfer', -1, '获得【' + pool[slot].displayName + '】', {
          targetSeats:[(source + i) % all.length], harvest:{stage:'Pick', key:1, slot},
        })
      }
      issue('PublicReveal', -1, effect, { targetSeats:[], harvest:{stage:'Close', key:1} })
    } else if (effect === '顺手牵羊' || effect === '过河拆桥') {
      const take = effect === '顺手牵羊'
      const field: CardSnapshot = take
        ? { id:16, kind:'BaguaFormation', suit:'Club', rank:2, rankText:'2', displayName:'八卦阵' }
        : { id:17, kind:'Indulgence', suit:'Heart', rank:6, rankText:'6', displayName:'乐不思蜀' }
      if (take) players[target].equipment = [field]
      else players[target].judgment = [field]
      issue(take ? 'CardTransfer' : 'CardDiscard', target, (take ? '获得' : '弃置') + '【' + field.displayName + '】', {
        originSeat:source, originZone:take ? 'Equipment' : 'Judgment', targetSeats:take ? [source] : [],
        publicCard:field, publicCardId:field.id, cardKind:field.kind,
      })
    }
  } else if (effect === '判定') {
    issue('Judgment',target,'闪电 · ♠7',{cardKind:cards[0].kind, publicCard:cards[0]})
  } else if (effect === '技能') issue('Skill', source, roster[source][2])
  else {
    const card = cards[effect === '火杀' ? 1 : effect === '雷杀' ? 2 : effect === '桃' ? 4 : effect === '出牌' ? 5 : 0]
    issue('Card', source, card.displayName, { cardKind:card.kind, publicCard:card, nature, targetSeats: effect === '出牌' ? [] : [target] })
    if (effect === '闪') issue('Response', target, '打出闪', {cardKind:'Dodge', publicCard:cards[3], targetSeats:[]})
    else if (effect === '桃') issue('Recovery', source, '+1', {hpDelta:1, remainingHp:4})
    else if (effect === '出牌') issue('Draw', source, '摸牌', {drawCount:2, targetSeats:[source]})
    else {
      issue('Damage', source, '−1', {hpDelta:-1, remainingHp:players[target].hp-1, nature})
      if (effect === '阵亡') issue('Death', target, '阵亡')
    }
  }
  return {initial, cues, showTransfers}
}

export function Practice({ profile, close }: { profile: Profile; close: () => void }) {
  const [from, setFrom] = useState(0)
  const [to, setTo] = useState(4)
  const [effect, setEffect] = useState<Effect>('火杀')
  const onTricks = tricks.some(t => t === effect)
  const battle = useMemo(() => scene(effect, from, to), [effect, from, to])
  const [visible, show] = useState(battle.initial)
  const [serial, rewind] = useState(0)
  const [moving, setMoving] = useState(false)
  const [paused, setPaused] = useState(false)
  const slider = useRef<HTMLInputElement>(null)
  const percent = useRef<HTMLSpanElement>(null)
  // The clock ticks every frame. Only the transport needs each new value.
  function setProgress(value: number) {
    if (slider.current) slider.current.value = String(value)
    if (percent.current) percent.current.textContent = value + '%'
  }
  const [speed, setSpeed] = useState(1)
  const sounds = useBattleSounds(profile.prefs)
  const {director,host,failed} = useDirector(0, paused ? 0 : speed,
    (cue, scrubbing) => {
      if (!scrubbing) sounds.current?.play(cue)
      show(current => {
        const next = impact(current,cue)
        if (battle.showTransfers) return next
        // Practice keeps the same six launch points for repeatable scrubbing.
        return { ...next, players: next.players.map((p,i) => ({...p, hand:battle.initial.players[i].hand,
          handCount:battle.initial.players[i].handCount})) }
      })
    },
    () => { setMoving(false); setProgress(100) }, value => setProgress(Math.round(100 * value)))

  useEffect(() => {
    if (director) roster.forEach(([,name,skill],seat) => director.preparePortrait(seat,name,[skill]))
  }, [director])

  useLayoutEffect(() => {
    if (!director) return
    show(battle.initial)
    setMoving(true)
    setProgress(0)
    director.preview(battle.cues)
  }, [director, battle, serial])

  function seek(position: number) {
    sounds.current?.stop()
    setPaused(true)
    setMoving(position < 100)
    show(battle.initial)
    director?.preview(battle.cues, position / 100)
  }

  function play(next: Effect = effect) {
    sounds.current?.stop()
    setEffect(next)
    setPaused(false)
    rewind(v => v + 1)
  }
  function choose(label: string, value: number, other: number, select: (id: number)=>void) {
    return <select aria-label={label} value={value} onChange={e => { select(+e.target.value); play() }}>
      {battle.initial.players.map(p => <option key={p.seat} value={p.seat} disabled={other === p.seat}>{p.generalName}</option>)}
    </select>
  }
  return <main className="battle practice">
    <header className="bar game-nav">
      <div className="tools">
        <button className="text-button" onClick={close}><ArrowLeft/>大厅</button>
        <div className="segments preview-group">
          <button aria-pressed={!onTricks} onClick={() => play('火杀')}>基础与技能</button>
          <button aria-pressed={onTricks} onClick={() => play('万箭齐发')}>锦囊与判定</button>
        </div>
      </div>
      <h1>演武场</h1>
      <div className="tools">
        {choose('出手武将',from,to,setFrom)}<ArrowRight size={17}/>{choose('目标武将',to,from,setTo)}
        <button className="icon sound-option" aria-label="战斗音效" aria-pressed={profile.prefs.sounds}
          title={profile.prefs.sounds ? '关闭战斗音效' : '开启战斗音效'}
          onClick={() => profile.update({sounds:!profile.prefs.sounds})}>
          {profile.prefs.sounds ? <Volume2/> : <VolumeX/>}
        </button>
        <Fullscreen/>
      </div>
    </header>
    <Table viewer={0} prefs={paused ? {...profile.prefs,effects:false} : profile.prefs} table={visible} practice controls={
      <div className="practice-panel">
        <div className={'presets' + (onTricks ? ' trick-presets' : '')}>{(onTricks ? tricks : effects).map(e => <button key={e} disabled={!director} aria-pressed={e === effect}
          onClick={() => play(e)}>{e}</button>)}</div>
        <div className="transport">
          <button className="icon" aria-label="重播" title="重播" disabled={!director} onClick={() => play()}><RotateCcw/></button>
          <button className="icon" aria-label={moving && !paused ? '暂停' : '播放'} disabled={!director}
            onClick={() => moving ? setPaused(!paused) : play()}>{moving && !paused ? <Pause/> : <Play/>}</button>
          <input type="range" min="0" max="100" step="1" ref={slider} defaultValue="0" aria-label="演出进度"
            disabled={!director} onChange={e => seek(+e.target.value)}/>
          <span ref={percent}>0%</span>
          <select aria-label="预览速度" value={speed} onChange={e => setSpeed(+e.target.value)}>
            {[.25,.5,.7,1,2].map(n => <option key={n} value={n}>{n}×</option>)}
          </select>
        </div>
        {!director && <span>{failed ? '演出初始化失败，请刷新页面重试' : '正在载入特效'}</span>}
      </div>}/>
    <div className="fx-host" aria-hidden="true" ref={host}/>
  </main>
}
