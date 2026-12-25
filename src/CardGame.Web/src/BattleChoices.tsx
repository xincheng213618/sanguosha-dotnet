import { useEffect, useState, type CSSProperties, type ReactNode } from 'react'
import { Check, ChevronLeft, ChevronRight, LoaderCircle, Search } from 'lucide-react'
import { cardIndex, portrait, roles, rolesInfo } from './art'
import { Modal } from './Controls'
import { CardFace, cardLabel } from './BattleCards'
import { BattleArrangement } from './BattleArrangement'
import { WushuangDraft, WushuangOpening } from './WushuangDraft'
import { affiliation, displaySeat, factionName, generals, seatTitle } from './game/board'
import { cardPip } from './game/materials'
import { cardNameChoice, handSlotCount, hiddenSlot, jinzhiSkill } from './game/selection'
import { rosterChoices, type GeneralOffer } from './game/roster'
import type { GameSnapshot, GeneralChoice, LanAction, PlayerSnapshot, RoomView } from './game/protocol'
import type { Decision } from './game/useDecision'
import type { Preferences } from './preferences'
import { api } from './transport'
import './wushuang/ZonePicker.css'

function TeammateDraft({mode, draft, prefs}: {
  mode: string; draft: NonNullable<GameSnapshot['dragonBoatDraft']>; prefs: Preferences
}) {
  const [roster, setRoster] = useState<GeneralChoice[]>([])
  useEffect(() => {
    let active = true
    api.modeGenerals(mode).then(data => { if (active) setRoster(data) }).catch(() => {})
    return () => { active = false }
  }, [mode])
  return <aside className="teammate-draft">
    <strong>同船 {draft.teammateSeat + 1} 号位候选</strong>
    {draft.generalIds.map(id => {
      const general = roster.find(g => g.id === id)
      return <span key={id} title={general?.skills.map(s => s.name + '　' + s.description).join('\n')}>
        <img src={portrait(id, prefs.skins, general?.portraitKey ?? undefined)} alt=""/>{general?.name}
      </span>
    })}
  </aside>
}

function Abilities({general}: {general: GeneralChoice}) {
  return <div className="abilities">
    {general.skills.map(s => <p key={s.id ?? s.name}><b>{s.name}</b>{s.description}</p>)}
  </div>
}

const pageLimit = 30
interface DraftProps {
  busy: boolean
  d: Decision; me: PlayerSnapshot; prefs: Preferences; game: GameSnapshot; view: RoomView
  changeRole?: (role?: 'Lord' | 'Loyalist' | 'Rebel' | 'Renegade') => void
}

export function Draft(props: DraftProps) {
  const { game, d, me, prefs, view } = props
  if (game.wushuang) return <WushuangDraft d={d} prefs={prefs} first={game.wushuang.firstNormalSeat === me.seat}
    mode={view.room.modeId}/>
  return <RegularDraft {...props}/>
}

function RegularDraft({ d, me, prefs, game, view, changeRole, busy }: DraftProps) {
  const [rolePicker, selectRole] = useState(false)
  const [query, search] = useState('')
  const [filter, pickFaction] = useState('')
  const [edition, pickEdition] = useState('')
  const [previews, setPreviews] = useState(new Map<string,string>())
  const [page, go] = useState(0)
  const chosen = d.selectedAction?.general
  const offers = d.options.filter((a): a is GeneralOffer => !!a.general)
  const roster = d.options.filter(a => a.kind === 'RequestGeneralRoster')
  const { list:choices, families, health }=rosterChoices(offers,d.prompt?.choices ?? [],previews,filter,edition,query)
  const expanded = offers.length > 3 || families.size > 0 && choices.length < offers.length
  const all = offers.length > 9 || roster.some(a=>a.fullRoster===false)
  const editions = [...new Set(offers.flatMap(a => a.general.rosterCategory ?? []))]
    .sort((a,b) => Number(b === '自定义') - Number(a === '自定义') || a.localeCompare(b,'zh-CN'))
  const visible = choices.slice(page * pageLimit, (page + 1) * pageLimit)
  const factionIds = [...new Set(offers.flatMap(a => a.general.factionId ?? []))]
  const role = affiliation(me, me.seat, game, view.room)
  const primary = generals(me, me.seat).primary
  const lord = game.players.find(p => p.seat !== me.seat && p.isRoleRevealed && p.role === 'Lord' &&
    p.isGeneralPublic && !p.identityConcealed && p.generalName)
  const second = !!primary && !me.secondaryGeneralId
  const current = (chosen && choices.find(c=>c.action.general.id===chosen.id)) || visible[0]
  const focus = current?.action.general
  function pick(action:GeneralOffer) {
    if(d.disabled) return
    const family=families.get(action.general.id)
    if(family) setPreviews(previous=>new Map(previous).set(family,action.general.id))
    d.selectAction(action.id)
  }
  function resetChoice() {
    go(0)
    if (chosen) d.clear()
  }
  useEffect(() => {
    function key(event: KeyboardEvent) {
      if (event.repeat || event.ctrlKey || event.metaKey || event.altKey || event.isComposing ||
        !/^[1-9]$/.test(event.key) || document.querySelector('dialog[open]') ||
        (event.target instanceof HTMLElement && event.target.closest('input,select,textarea'))) return
      const index = Number(event.key) - 1
      const action = visible[index]?.action
      if (action) {
        event.preventDefault()
        pick(action)
        document.querySelectorAll<HTMLButtonElement>('.draft .candidate')[index]?.focus()
      }
    }
    window.addEventListener('keydown', key)
    return () => window.removeEventListener('keydown', key)
  }, [visible, d])
  return <section className={'draft' + (expanded ? ' expanded' : '')} aria-label="选择武将">
    <h1>{second ? '选定副将' : game.modeKind === 'NationalWarLite' ? '选定主将' : '择将出征'}</h1>
    <p className="draft-role">
      {role && (view.quickIdentity && changeRole
        ? <button className="role-change" disabled={d.disabled} aria-label="改选身份" onClick={()=>selectRole(true)}>
            <strong>{role}</strong> 改选身份</button>
        : <b>{role}</b>)}
      {lord && <b className="draft-lord" title={lord.skills?.map(s => s.name + '　' + s.description).join('\n')}>
        <img src={portrait(lord.generalId,prefs.skins,lord.portraitKey ?? undefined)} alt=""/>
        主公　{lord.generalName}
      </b>}
      {second && <b>主将　{primary.name}</b>}
      {game.modeKind === 'NationalWarLite' ? '双将暗置，亮将后公开势力。' :
        (me.role && rolesInfo[me.role]) || d.prompt?.prompt}
    </p>
    {rolePicker && changeRole && <Modal title="改选身份" close={()=>selectRole(false)}>
      <p>保留当前玩法、牌堆和起手设置。换身份会重新开局，候选武将将重新抽取。</p>
      <div className="draft-identities">
        {(['Lord','Loyalist','Rebel','Renegade'] as const).map(id =>
          <button key={id} aria-label={roles[id]} disabled={d.disabled || id === me.role}
            onClick={()=>{selectRole(false);changeRole(id)}}>
            <b>{roles[id]}</b><span>{rolesInfo[id]}</span>
          </button>)}
        <button disabled={d.disabled} onClick={()=>{selectRole(false);changeRole()}}>随机身份</button>
      </div>
    </Modal>}
    {game.dragonBoatDraft && <TeammateDraft mode={view.room.modeId} prefs={prefs} draft={game.dragonBoatDraft}/>}
    {all && <div className="draft-filter">
      <label><Search size={16}/><input aria-label="搜索武将或技能" placeholder="武将或技能" value={query} disabled={d.disabled}
        onChange={e => { search(e.target.value); resetChoice() }}/></label>
      {editions.length > 1 && <select aria-label="筛选系列" disabled={d.disabled} value={edition}
        onChange={e => { pickEdition(e.target.value); resetChoice() }}>
        <option value="">全部系列</option>
        {editions.map(name => <option value={name} key={name}>{name}</option>)}
      </select>}
      <select aria-label="筛选势力" disabled={d.disabled} value={filter} onChange={e => { pickFaction(e.target.value); resetChoice() }}>
        <option value="">全部势力</option>
        {factionIds.map(id => <option value={id} key={id}>{factionName(id)}</option>)}
      </select>
      <button className="icon" aria-label="上一页武将" disabled={!page} onClick={() => go(page - 1)}><ChevronLeft/></button>
      <span>{page + 1} / {Math.max(1, Math.ceil(choices.length / pageLimit))}</span>
      <button className="icon" aria-label="下一页武将" disabled={(page + 1) * pageLimit >= choices.length}
        onClick={() => go(page + 1)}><ChevronRight/></button>
    </div>}
    <div className={'draft-content' + (expanded ? ' roster' : '')}>
      <div className="offer" data-count={visible.length} data-fit={visible.length >= 7 && visible.length <= 15
        ? visible.length <= 8 ? 'four' : 'five' : undefined}>
        {!visible.length && <p>没有匹配的武将</p>}
        {visible.map(({family,action,action:{general:g},versions}) => <button className="candidate" key={family} aria-label={g.name}
          aria-pressed={chosen?.id === g.id} disabled={d.disabled} onClick={() => pick(action)}>
          <div className="candidate-art">
            <img src={portrait(g.id, prefs.skins, g.portraitKey ?? undefined)} alt=""/>
            {g.factionId && <span className={'tag ' + g.factionId}>{factionName(g.factionId)}</span>}
            <h2 style={{'--letters':Math.max(1,Array.from(g.name).length)} as CSSProperties}>{g.name}</h2>
            {versions.length>1 && <span className="edition-count">{versions.length} 版</span>}
            <span className="base-hp" title="基础体力">{g.baseHp > 7 ? '♥ ' + g.baseHp : '♦'.repeat(Math.max(0, g.baseHp))}</span>
            {chosen?.id === g.id && <span className="picked"><Check/></span>}
          </div>
          {!expanded && <Abilities general={g}/>}
        </button>)}
      </div>
      {expanded && focus && <aside className="draft-details"><h2>{focus.name}</h2>
        {current.versions.length>1 && <nav aria-label="切换武将版本" className="edition-chooser">
          {current.versions.map(a=><button key={a.id} disabled={d.disabled}
            aria-pressed={chosen?.id===a.general.id} data-current={focus.id===a.general.id}
            onClick={()=>pick(a)}>{a.general.variant || a.general.name}</button>)}
        </nav>}
        {health.get(focus.id) && <p className="health-preview">{health.get(focus.id)}</p>}
        <Abilities general={focus}/></aside>}
    </div>
    <div className="draft-buttons">
      {roster.map(a => <button className="secondary" disabled={d.disabled} key={a.id}
        onClick={() => d.submitAction(a.id)}>{a.label}</button>)}
      <button className="primary deploy" disabled={!d.canConfirm} onClick={d.confirm} aria-live="polite" aria-busy={busy}>
        {busy ? <><LoaderCircle size={18} className="spin" aria-hidden/>准备中</> : chosen ? '确认出征' : '请选择武将'}
      </button>
    </div>
  </section>
}

function Option({action, d, game}: {action: LanAction; d: Decision; game: GameSnapshot}) {
  if (d.conversionStart === action.id) return <button disabled={d.disabled}
    onClick={() => d.selectSkill(jinzhiSkill)}>发动锦织</button>
  if (d.selectedSkillId === jinzhiSkill && action.kind === 'UseProgramSkill' &&
      action.skillId === jinzhiSkill && action.playedCardKind) {
    const info = cardIndex.get(action.playedCardKind)
    return <button aria-pressed={d.selectedAction?.id === action.id} title={info?.description}
      disabled={d.disabled} onClick={() => d.selectAction(action.id)}>
      <CardFace kind={action.playedCardKind}/>{info?.displayName || action.label}
    </button>
  }
  const slots = handSlotCount(game, action)
  if (slots) {
    const distinguish = d.options.filter(a => handSlotCount(game,a) > 0).length > 1
    return <>{Array.from({length:slots},(_,i) => {
      const label = action.label + ' · 暗手牌位 ' + (i + 1)
      return <button key={i} data-hand-slot={i} disabled={d.disabled} title={label} aria-label={label}
        onClick={() => d.chooseHandSlot(action.id,i)}>
        <CardFace label={d.zonePicker ? '暗牌' : '暗 ' + (i + 1)}/>
        {d.zonePicker ? <span className="ws-zone-caption">手牌 {i + 1}</span> :
          distinguish ? action.label : '手牌 ' + (i + 1)}
      </button>
    })}</>
  }
  const material = action.targetCardId != null && d.materials.get(action.targetCardId)
  if (d.zonePicker) {
    // A numbered back above is never a position in the viewer's hand list.
    // An explicit card ID may show only a face projected for this target.
    const source = material && material.seat === action.fixedTargetSeats[0] && material.zone !== 'Private' ? material : null
    const face = source?.card
    const area = !face ? '暗牌' : source.zone === 'Equipment' ? '装备' : source.zone === 'Judgment' ? '判定' :
      source.zone === 'Public' ? '明牌' : '手牌'
    return <button disabled={d.disabled} title={source?.label ?? action.label}
      aria-label={face ? face.displayName + ' ' + action.label : action.label}
      onClick={() => d.submitAction(action.id)}>
      <CardFace card={face ?? undefined}/><span className="ws-zone-caption">{area}</span>
    </button>
  }
  const slot = action.kind === 'RevealGeneral' ? ' reveal-general' : ''
  const choice = action.kind === 'Choice' ? d.prompt?.choices.find(c => 'choice:' + c.id.value === action.id) : undefined
  const passRescue = d.prompt?.kind === 'RescueDying' && choice?.parameters.response === 'let-die'
  const named = cardNameChoice(choice,cardIndex)
  const opaque = hiddenSlot(choice)
  const hand = (action.kind === 'Snatch' || action.kind === 'Dismantlement') && action.targetCardId == null
  const alternative = d.lockedCard && action.fixedCardIds.length === 1 && d.materials.get(action.fixedCardIds[0])
  const face = material || alternative || (choice?.cards.length === 1 && d.materials.get(choice.cards[0]))
  const showFace = face && face.card && (material || alternative || ['Judgment','Equipment','Other'].includes(face.zone))
  const sources = !showFace && action.kind === 'Choice' && action.fixedCardIds.length
    ? action.fixedCardIds.flatMap(id => d.materials.get(id)?.card ?? []).map(cardPip).join(' ') : ''
  return <button aria-pressed={d.staged?.selectedOptions.has(action.id) || d.selectedAction?.id === action.id} disabled={d.disabled}
    title={named ? cardIndex.get(named)?.description : face ? face.label : undefined}
    className={(action.isDecline ? 'decline' : '') + slot} onClick={() => d.submitAction(action.id)}>
    {showFace && face && face.card && <CardFace card={face.card}/>}
    {(opaque != null || hand) && <CardFace label={opaque == null ? '暗牌' : '暗 ' + (opaque + 1)}/>}
    {named && <CardFace kind={named}/>}
    {sources && <span className="cost-pips">{sources}</span>}{passRescue ? '放弃本次救援' : action.label}
  </button>
}

function OpeningHand({d,me,duel}: {d:Decision; me:PlayerSnapshot; duel:boolean}) {
  const [filter, search] = useState('')
  const choices = new Map(d.prompt?.choices.map(c => ['choice:' + c.id.value,c]))
  const first = me.hand.find(c => d.availableCards.includes(c.id))
  const selected = me.hand.find(c => d.selectedCards.includes(c.id))
  const entries = d.options.map(a => {
    const choice = choices.get(a.id)
    const kind = choice?.parameters.kind
    const info = kind ? cardIndex.get(kind) : undefined
    return {action:a, type:choice?.parameters.action, kind, info, name:info?.displayName || choice?.description || a.label}
  })
  const word = filter.trim().toLocaleLowerCase()
  const results = entries.filter(e => e.type === 'replace' && selected && e.action.fixedCardIds.includes(selected.id) &&
    (!word || [e.name,e.info?.categoryName,e.kind].some(x => x?.toLocaleLowerCase().includes(word))))
  if (duel && !selected) return <WushuangOpening d={d} count={me.hand.length} first={first?.id}
    reroll={entries.find(e => e.type === 'reroll')?.action} confirm={entries.find(e => e.type === 'confirm')?.action}/>
  return <div className={'decision opening-hand' + (duel ? ' ws-swap' : '')} aria-label="当前操作" data-prompt="OpeningHand">
    <div className="hint" role="status">
      {selected ? <>替换【{cardLabel(selected)}】 · 点击其他手牌可改选</> :
        <>起手牌仅你可见{first ? ' · 选择手牌可按牌名替换' : ''}</>}
    </div>
    {!selected ? <div className="actions">
      {first && <button className="secondary" disabled={d.disabled} onClick={() => d.selectCard(first.id)}>按牌名换牌</button>}
      {entries.map(({action:a,type}) => <button className={type === 'confirm' ? 'primary' : 'secondary'}
        key={a.id} disabled={d.disabled} onClick={() => d.submitAction(a.id)}>
        {type === 'confirm' ? '确定起手牌' : type === 'reroll' ? '重新发牌' : a.label}
      </button>)}
    </div> : <>
      <div className="opening-search">
        <label className="choice-filter"><Search size={14}/><input type="search" aria-label="搜索换入牌名"
          value={filter} onChange={e => search(e.target.value)} placeholder="输入牌名或类别"
          onKeyDown={e => {
            if (e.nativeEvent.isComposing || e.repeat) return
            if (e.key === 'Escape') {
              e.preventDefault()
              if (filter) search('')
              else d.clear()
            }
            if (e.key === 'Enter' && results.length === 1) {
              e.preventDefault()
              d.submitAction(results[0].action.id)
            }
          }}/><small>{results.length}</small></label>
        <button className="secondary" disabled={d.disabled} onClick={d.clear}>取消换牌</button>
      </div>
      <div className="action-options" aria-label="可换入的牌">
        {results.map(({action:a,kind,info,name}) =>
          <button key={a.id} disabled={d.disabled} aria-label={'换为 ' + name} title={info?.description}
            onClick={() => d.submitAction(a.id)}><CardFace kind={kind} label={name}/>{name}</button>)}
        {!results.length && <button onClick={() => search('')}>未找到可换的牌，清空搜索</button>}
      </div>
    </>}
  </div>
}

function Options({d,game,options}: {d: Decision; game: GameSnapshot; options: LanAction[]}) {
  const [filter, search] = useState('')
  const long = !d.zonePicker && options.length > 12
  const visible = long && filter ? options.filter(a => a.isDecline || a.label.includes(filter.trim())) : options
  return <>
    {long && <label className="choice-filter"><Search size={14}/><input type="search" aria-label="搜索操作" value={filter}
      onChange={e => search(e.target.value)} placeholder={'筛选 ' + options.length + ' 个选项'}/></label>}
    <div className={'action-options' + (d.zonePicker ? ' ws-zone-options' : '')}>
      {visible.map(a => <Option key={a.id} action={a} d={d} game={game}/>)}
      {!visible.length && <button onClick={() => search('')}>清除筛选</button>}
    </div>
  </>
}

function ReferenceCards({game,d,shownId}: {d: Decision; game: GameSnapshot; shownId?: number}) {
  const selectable = new Set(d.extraCards.map(c => c.id))
  const rows = d.deckOrder ? [
    {name:'牌堆顶', cards:d.deckOrder.top}, {name:'牌堆底', cards:d.deckOrder.bottom},
  ] : [
    {name:'仅你可见', cards:d.prompt ? game.privateRevealedCards ?? [] : []},
    {name:'已亮出', cards:game.harvestPickerSeat != null ? [] : (game.publicRevealedCards ?? []).filter(c => c.id !== shownId)},
  ]
  const visible = rows.map(row => ({...row, cards:row.cards.filter(c => !selectable.has(c.id))})).filter(row => row.cards.length)
  if (!visible.length) return null
  return <div className="reference-cards">{visible.map(({name,cards}) => <section key={name}>
    <b>{name}</b>{cards.map(card => <CardFace key={card.id} card={card}/>)}
  </section>)}</div>
}

function equipmentPrompt(d: Decision, game: GameSnapshot) {
  if (d.bagua) {
    const recipient = game.players.find(p => p.seat === d.bagua?.forSeat)
    const who = recipient && seatTitle(recipient,game.humanSeat,game.tableOrder)
    const prompt = who ? '是否发动【八卦阵】替' + who + '打出【闪】？' : '是否发动【八卦阵】？'
    return {prompt, ...d.bagua}
  }
  if (d.choosingFan) return {prompt:'是否发动【朱雀羽扇】，将本次【杀】改为【火杀】？',
    activate:d.choosingFan.fire, pass:d.choosingFan.normal}
  const prompt = d.prompt
  if (!prompt || prompt.choices.length !== 2 || d.options.length !== 2) return
  const keys = prompt.kind === 'IceSword' ? ['ice-sword-activate','ice-sword-damage'] :
    prompt.kind === 'ZhuqueFan' ? ['zhuque-fan-fire','zhuque-fan-normal'] : null
  if (!keys) return
  const [activate,pass] = keys.map(key => {
    const choice = prompt.choices.find(c => c.parameters.action === key)
    return choice && d.options.find(a => a.id === 'choice:' + choice.id.value)
  })
  if (activate && pass) return {prompt:prompt.prompt, activate, pass}
}

export function Prompt({d, me, game, advice, shownId, clock, waiting}: {
  shownId?: number; d: Decision; me: PlayerSnapshot; game: GameSnapshot; advice?: ReactNode; clock?: ReactNode; waiting?: string
}) {
  if (d.arrangement.active) return <BattleArrangement d={d} clock={clock}/>
  if (d.prompt?.kind === 'OpeningHand') return <OpeningHand d={d} me={me} duel={!!game.wushuang}/>
  if (!d.prompt) return <>
    <ReferenceCards d={d} game={game} shownId={shownId}/>
    <p className="waiting-action">{waiting ? '等待' + waiting + '出牌' : me.isResting ? '休整中' : me.isAlive ? '等待其他玩家行动' : '已阵亡 · 正在观战'}</p>
    {clock}
  </>
  const equipment = equipmentPrompt(d,game)
  if (equipment) return <div className="decision" aria-label="当前操作" data-prompt={d.choosingFan ? 'ZhuqueFan' : d.prompt.kind}>
    <div className="hint" role="status">{equipment.prompt}</div>
    {clock}
    <div className="actions">
      <button className="primary" disabled={d.disabled} title={equipment.activate.label} onClick={() => d.submitAction(equipment.activate.id)}>发动</button>
      <button className="secondary" disabled={d.disabled} title={equipment.pass.label} onClick={() => d.submitAction(equipment.pass.id)}>不发动</button>
    </div>
  </div>
  const play = d.prompt.kind === 'PlayCard'
  const rescue = d.prompt.kind === 'RescueDying' ? game.players.find(p =>
    p.seat === (d.prompt?.targetSeat ?? d.prompt?.sourceSeat)) : undefined
  const victim = rescue && (rescue.seat === me.seat ? '你' :
    (rescue.isGeneralPublic || rescue.isSecondaryGeneralPublic ? displaySeat(rescue.seat,game.tableOrder) + ' 号位 · ' : '') +
    seatTitle(rescue,me.seat,game.tableOrder))
  const skill = d.prompt.skillPrompt
  const reveal = d.prompt.kind === 'FireAttackReveal'
  const instruction = !d.staged && !reveal && d.hasSelection && !play ? d.prompt.prompt : ''
  const active = d.selectedAction
  const materials = d.extraCards.filter(m => m.zone !== 'Equipment' || m.seat !== me.seat)
  const declines = d.options.filter(a => a.isDecline)
  const skip = declines.length === 1 && !d.staged ? declines[0] : null
  const other = d.options.filter(a => a !== skip)
  // Keep short textual skill branches beside confirm/pass. Card backs,
  // private reveals and large catalogs need a separate, scrollable row.
  const inline = !play && !d.staged && d.prompt.kind !== 'SelectFaction' && other.length <= 6 && other.every(a => {
    if (a.kind !== 'Choice' || a.fixedCardIds.length || a.fixedTargetSeats.length) return false
    const choice = d.prompt!.choices.find(c => 'choice:' + c.id.value === a.id)
    return !choice?.contentIds?.length && hiddenSlot(choice) == null && !cardNameChoice(choice,cardIndex)
  })
  const pick = play || d.staged || d.hasSelection || d.canConfirm || d.availableCards.length ||
    d.availableTargets.length || d.railSkills.size || (!d.options.length && !d.endAction)
  const skillMode = !!d.selectedSkillId && (play || d.railSkills.has(d.selectedSkillId))
  const output = !d.selectedCards.length && d.viewAs.size && d.viewAs.size === d.availableCards.length
    ? d.viewAs.get(d.availableCards[0]) : undefined
  const asName = output && d.availableCards.every(id => d.viewAs.get(id) === output) && cardIndex.get(output)?.displayName
  const cost = active && (active.kind === 'UseEquipmentEffect' || active.kind === 'UseProgramSkill' && !skillMode)
  return <div className="decision" aria-label="当前操作" data-prompt={d.prompt.kind}>
    <ReferenceCards d={d} game={game} shownId={shownId}/>
    <div className="hint" role="status">
      {rescue && <b className="rescue">{victim} 濒死{!rescue.hpUndefined && rescue.hp <= 0 &&
        ' · 还需回复 ' + (1 - rescue.hp) + ' 点体力'}</b>}
      {d.lockedCard && <small>幻惑锁定 · {d.lockedCard.displayName}　仍需确认使用</small>}
      {d.materialKind ? <small>当【{cardIndex.get(d.materialKind)?.displayName ?? d.materialKind}】使用</small>
        : cost && active.label !== d.hint && <small>{active.label}</small>}
      {!rescue && instruction && instruction !== d.hint && <small>{instruction}</small>}
      {skill?.name && !d.hint.includes(skill.name) && !instruction.includes(skill.name) && !d.staged && <b>{skill.name}　</b>}
      {(!rescue || d.hasSelection) && <span>{reveal ? d.prompt.prompt :
        asName ? '请选择一张牌当【' + asName + '】' + (play ? '使用' : '打出') : d.hint}</span>}
    </div>
    {clock}
    {materials.length > 0 && <div className="available-materials">
      {materials.map(m => <button aria-pressed={d.selectedCards.includes(m.id)} disabled={d.disabled} key={m.id}
        aria-label={m.label} title={m.label} onClick={() => d.selectCard(m.id)}>
        {m.card && <CardFace card={m.card}/>}<span>{m.label.split(' · ')[0]}</span>
      </button>)}
    </div>}
    {!inline && other.length > 0 && <Options d={d} game={game} options={other}/>}
    {(!!pick || skip || inline && other.length > 0) && <div className="actions">
      {!!pick && <button className="primary" disabled={!d.canConfirm} onClick={d.confirm}>{d.confirmLabel}</button>}
      {inline && other.map(a => <Option key={a.id} action={a} d={d} game={game}/>)}
      {skip && !skillMode ? <Option action={skip} d={d} game={game}/> : !!pick &&
        <button className="secondary" disabled={!d.hasSelection || d.disabled} onClick={d.clear}>{d.staged ? '清空' : '取消'}</button>}
      {d.recommendDiscard && <button className="secondary" disabled={d.disabled}
        title="仅预选，可手动调整后再确认" onClick={d.recommendDiscard}>推荐弃牌</button>}
      {d.addAllHand && <button className="secondary" disabled={d.disabled}
        title="保留已选的装备，只补选可弃置的手牌" onClick={d.addAllHand}>全选手牌</button>}
      {d.endAction && <button className="secondary" disabled={d.disabled} aria-label="结束出牌" onClick={d.endPlay}>结束</button>}
      {!skillMode && advice}
    </div>}
  </div>
}
