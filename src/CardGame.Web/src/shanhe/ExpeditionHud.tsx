import { useEffect, useId, useRef, type CSSProperties, type KeyboardEvent, type ReactNode } from 'react'
import { cardIndex, equipmentArt, factions, numerals, portrait } from '../art'
import { CardFace } from '../CardFace'
import { cardPip, suits } from '../game/materials'
import { rarity, useJourney } from './api'
import { BonusLine, CompanionRules, TacticSeal, useLoadout } from './Inventory'
import type { Expedition, StartingCard } from './protocol'
import { rewardText } from './rewardText'
import { printedCard } from '../game/printedCard'
import './ExpeditionHud.css'

const art = '/art/Shanhe/Hud/'

// Native popovers stay above the clipping rectangles of independently scrolling rows.
function place(panel: HTMLElement, button: HTMLElement) {
  const { top, bottom, left, width } = button.getBoundingClientRect()
  if (!panel.matches(':popover-open')) panel.showPopover()
  const above = top > innerHeight - bottom
  panel.style.maxHeight = Math.min(360, (above ? top : innerHeight - bottom) - 8) + 'px'
  panel.style.top = (above ? top - panel.offsetHeight : bottom) + 'px'
  panel.style.left = Math.max(6, Math.min(innerWidth - panel.offsetWidth - 6, left + (width - panel.offsetWidth) / 2)) + 'px'
}

function Rule({ label, note, className, children, slot }: {
  label: string; note: ReactNode; className: string; children: ReactNode; slot?: string | null
}) {
  const id = useId()
  const panel = useRef<HTMLDivElement>(null)
  const timer = useRef<number>(undefined)
  const cancel = () => window.clearTimeout(timer.current)
  useEffect(() => cancel, [])
  function show(button: HTMLButtonElement) {
    cancel()
    if (!document.querySelector('.exp-traits:popover-open')) place(panel.current!, button)
  }
  function leave() {
    cancel()
    timer.current = window.setTimeout(() => panel.current?.hidePopover(), 120)
  }
  function read(event: KeyboardEvent<HTMLButtonElement>) {
    const view = panel.current!
    if (event.key === 'Escape' && view.matches(':popover-open')) {
      event.preventDefault()
      event.stopPropagation()
      view.hidePopover()
      return
    }
    if (['PageDown', 'PageUp', 'Home', 'End'].includes(event.key)) {
      event.preventDefault()
      show(event.currentTarget)
      if (event.key === 'Home') view.scrollTop = 0
      else if (event.key === 'End') view.scrollTop = view.scrollHeight
      else view.scrollTop += view.clientHeight * (event.key === 'PageDown' ? .88 : -.88)
    }
  }
  return <>
    <button className={className} aria-label={label} aria-describedby={id} data-slot={slot || undefined}
      onFocus={e => show(e.currentTarget)} onClick={e => show(e.currentTarget)}
      onBlur={e => { if (!panel.current?.contains(e.relatedTarget)) leave() }} onKeyDown={read}
      onPointerMove={e => {
        if (e.pointerType !== 'mouse' || e.buttons) return
        if (panel.current?.matches(':popover-open')) cancel()
        else show(e.currentTarget)
      }}
      onPointerLeave={e => { if (e.pointerType === 'mouse') leave() }}>
      {children}
    </button>
    <div className="exp-readout" role="tooltip" id={id} ref={panel} popover="auto" tabIndex={-1}
      onPointerEnter={cancel} onPointerLeave={e => { if (e.pointerType === 'mouse') leave() }}>
      <strong>{label}</strong>{note}
    </div>
  </>
}

function Carry({ card, index, equipment }: { card: StartingCard; index: number; equipment?: boolean }) {
  const printed = printedCard(card, index)
  const name = printed.displayName
  const strip = equipment && equipmentArt(card.kind)
  const info = cardIndex.get(card.kind)
  const red = card.suit === 'Heart' || card.suit === 'Diamond'
  return <Rule className={equipment ? 'exp-gear' : 'exp-card'} label={name + ' ' + cardPip(printed)} slot={info?.slot}
    note={<><small>{equipment ? '初始装备 · ' + (info?.slot || '装备') : '随身手牌'}</small>
      <p>{info?.description}</p></>}>
    {!equipment ? <CardFace card={printed}/> : <>
      {strip ? <img alt="" src={strip}/> : <span>{name}</span>}
      <b className={red ? 'red' : ''}>{printed.rankText}{suits[card.suit]}</b>
    </>}
  </Rule>
}

type Loadout = ReturnType<typeof useLoadout>

function Figure({ image, name, faction, hp, maxHp, rank }: {
  image: string; name: string; faction?: string | null; hp: number; maxHp: number; rank?: number
}) {
  const short = name.replace(/^SP/, '')
  return <>
    <img alt="" className="exp-portrait" src={image}/>
    <span className="exp-sash" data-faction={faction}>
      {!!faction && <b>{factions[faction]}</b>}{name.startsWith('SP') && <em>SP</em>}
      <span style={{ fontSize: Math.min(16, (name.startsWith('SP') ? 46 : 62) / short.length) + 'em' }}>{short}</span>
    </span>
    <span className="exp-life" role="img" aria-label={'体力 ' + hp + '/' + maxHp}>
      {rank && <b>{maxHp > 5 ? numerals[rank - 1] + '阶' : hp + '/' + maxHp}</b>}
      <span className={'exp-jade' + (hp <= 1 ? ' critical' : hp === 2 ? ' wounded' : '')}>
        {maxHp <= 5 ? Array.from({length: maxHp}, (_, i) => <i key={i} className={i < hp ? 'lit' : ''}/>) :
          <><i className={hp > 0 ? 'lit' : ''}/><small>{hp}/{maxHp}</small></>}
      </span>
    </span>
  </>
}

function Companion({ member }: { member: Expedition['companions'][number] }) {
  const { profile } = useJourney()
  const image = portrait(member.id, profile.prefs.skins, member.portraitKey)
  const note = <div className="exp-companion">
    <div className="exp-companion-art">
      <Figure name={member.name} image={image} faction={member.factionId} hp={member.baseHp} maxHp={member.baseHp}/>
      <img className="exp-mate-tag" alt="队友" src={art + 'rogue_mate_logo.png'}/>
    </div>
    <CompanionRules member={member}/>
  </div>
  return <Rule className="exp-mate" label={member.name} note={note}>
    <img alt="" src={image}/>
    <img alt="" className="exp-mate-tag" src={art + 'rogue_mate_logo.png'}/>
    <span>{member.name}</span>
  </Rule>
}

function Leader({ run, loadout, build }: { run: Expedition; loadout: Loadout; build: () => void }) {
  const { hero, portraitUrl, rankName, hp, maxHp } = loadout
  const traitId = useId()
  return <div className="exp-hero">
    {run.playerRank >= 4 && <img className="exp-frame" alt="" src={art + 'other_general_border' + (run.playerRank - 1) + '.png'}/>}
    <button className="exp-leader" aria-label="查看队伍" title={run.playerName + ' · ' + rankName} onClick={build}>
      <Figure image={portraitUrl} name={run.playerName} faction={hero?.factionId} hp={hp} maxHp={maxHp} rank={run.playerRank}/>
    </button>
    {!!run.startingEquipment.length && <div className="exp-gear-row">
      {run.startingEquipment.map((card, i) => <Carry key={i} card={card} index={i} equipment/>)}
    </div>}
    <button className="exp-trait-toggle" aria-label="查看武将特质" popoverTarget={traitId}
      onClick={e => {
        const panel = document.getElementById(traitId)!
        e.preventDefault()
        if (panel.matches(':popover-open')) panel.hidePopover()
        else place(panel, e.currentTarget)
      }}>
      <img src={art + 'cmn_btn_refine1.png'} alt="特质"/>
    </button>
    <section className="exp-readout exp-traits" role="dialog" aria-label="武将特质与构筑" popover="auto" id={traitId}>
      <strong>{run.playerName}</strong><small>{rankName}</small>
      {!!hero?.skills.length && <p>自带技能　{hero.skills.map(s => s.name).join('、')}</p>}
      <p>体力 {hp}/{maxHp}　{run.gold} 铜币</p>
      <p><BonusLine run={run}/></p>
      <p>额外技能 {run.extraSkills.length}/{run.extraSkillSlots}　战法 {run.tactics.length} 项</p>
      <button popoverTarget={traitId} popoverTargetAction="hide">关闭</button>
    </section>
  </div>
}

function Skills({ run, skills }: { run: Expedition; skills: Loadout['skills'] }) {
  const slots = Math.max(0, run.extraSkillSlots - run.extraSkills.length)
  const locked = run.lockedSkillSlots ?? 0
  if (!skills.length && !slots && !locked) return null
  return <div className="exp-track exp-skills" aria-label="武将技能" dir="rtl">
    {skills.map(s => <Rule className={'exp-skill' + (s.spent ? ' spent' : '')} key={s.id ?? s.name}
      label={s.name} note={<><small>{s.source}{s.spent && ' · 已使用'}</small><p>{rewardText(s.description)}</p></>}>
      <span style={{ '--letters': s.name.length } as CSSProperties}>{s.name}</span>
    </Rule>)}
    {Array.from({ length: slots }, (_, i) =>
      <span key={'empty' + i} className="exp-skill empty" role="img" aria-label="空技能槽" title="空技能槽，可学习额外技能"/>)}
    {Array.from({ length: locked }, (_, i) =>
      <span key={'locked' + i} className="exp-skill locked" title="后续通关后解锁"><span>未解锁</span></span>)}
  </div>
}

function Tactics({ tactics }: { tactics: Loadout['tactics'] }) {
  if (!tactics.length) return null
  // One extra column through twelve tactics is a display convention, not a limit.
  const count = 3 * (Math.ceil(tactics.length / 3) + (tactics.length <= 12 ? 1 : 0))
  return <div className="exp-track exp-tactics" aria-label="当前战法" dir="rtl">
    {tactics.map((item, i) => <Rule className="exp-tactic" key={i} label={item.name}
      note={<><small>{rarity[item.rarity || 1]} · 战法</small><p>{item.description}</p></>}>
      <TacticSeal item={item}/>
    </Rule>)}
    {Array.from({ length: count - tactics.length }, (_, i) =>
      <span key={'empty' + i} role="img" aria-label="空战法位" className="exp-tactic" title="获得更多战法后继续显示"/>)}
  </div>
}

// On the 1220 × 732 map, low objectives such as 武德 can cover a companion.
// Try the space above the skills and tactics, then show fewer portraits at a time.
function partyPosition(run: Expedition) {
  const top = 732 - 145 - 64 - 8 // bottom offset, portrait, scrollbar
  const marks = run.nodes.flatMap(({ available, landmark }) =>
    available && landmark && landmark.y + landmark.height + 18 > top ? [landmark] : []).sort((a, b) => b.x - a.x)
  const portraits = Math.min(226, 68 * run.companions.length - 4)
  for (const width of [portraits, 132, 64]) {
    if (width > portraits) continue
    let right = 1220 - 198
    for (const mark of marks) {
      if (mark.x < right && mark.x + mark.width > right - width) right = mark.x - 6
    }
    if (right - width >= 600) return { '--mate-inset': (1220 - right) + 'em', '--mate-width': width + 'em' } as CSSProperties
  }
}

export function ExpeditionHud({ run, build }: { run: Expedition; build: () => void }) {
  const loadout = useLoadout(run)
  const dock = useRef<HTMLElement>(null)
  useEffect(() => {
    const el = dock.current!
    function wheel(e: WheelEvent) {
      if (e.ctrlKey || e.shiftKey || e.deltaX || !e.deltaY || !(e.target instanceof Element) ||
          e.target.closest('.exp-readout')) return
      const row = e.target.closest<HTMLElement>('.exp-track')
      if (!row || row.scrollWidth <= row.clientWidth) return
      const prev = row.scrollLeft
      row.scrollLeft += e.deltaY * (e.deltaMode === 0 ? 1 : 30) * (row.dir === 'rtl' ? -1 : 1)
      if (row.scrollLeft !== prev) e.preventDefault()
    }
    el.addEventListener('wheel', wheel, { passive: false })
    return () => el.removeEventListener('wheel', wheel)
  }, [])
  return <section className="sh-expedition-hud" aria-label="武将与行装" ref={dock}>
    {!!run.startingCards.length && <div className="exp-track exp-cards" aria-label="随身手牌">
      {run.startingCards.map((card, i) => <Carry key={i} card={card} index={i}/>)}
    </div>}
    <Tactics tactics={loadout.tactics}/>
    <Skills run={run} skills={loadout.skills}/>
    {!!run.companions.length && <div className="exp-track exp-mates" aria-label="同行队友"
      style={partyPosition(run)}>
      {run.companions.map((member, i) => <Companion key={i} member={member}/>)}
    </div>}
    <Leader run={run} loadout={loadout} build={build}/>
  </section>
}
