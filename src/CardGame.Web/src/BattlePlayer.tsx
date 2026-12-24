import { useEffect, useState } from 'react'
import { cardIndex, portrait, rolesInfo } from './art'
import { Modal } from './Controls'
import { CardFace, Health, cardLabel } from './BattleCards'
import { duelTactics } from './DuelSkills'
import { affiliation, displaySeat, equipmentChanges, factionName, generals, seatTitle, type KnownGeneral } from './game/board'
import { playerPiles, type CardPile } from './game/materials'
import { handNotes, markerText, playerNotes } from './game/playerNotes'
import type { CardSnapshot, GameSnapshot, GeneralChoice, PlayerSnapshot, RoomView, ShanheTactic } from './game/protocol'
import { drawnTactic } from './shanhe/tacticArt'
import type { Preferences } from './preferences'
import { api, type CardText } from './transport'

const scopeNames: Record<string, string> = {Game: '本局', Round: '本轮', Turn: '本回合', Phase: '本阶段', Event: '本事件'}

export function TacticMark({tactic}: {tactic: ShanheTactic}) {
  return <span className={'battle-tactic grade-' + (tactic.rarity ?? 0)} title={tactic.name} aria-hidden>
    {tactic.icon ? <img src={tactic.icon} alt=""/> : drawnTactic(tactic.id) ?? tactic.name[0]}
  </span>
}

function effectTime(effect: NonNullable<PlayerSnapshot['activeEffects']>[number], order?: number[]) {
  switch (effect.expiry) {
    case 'NextSourceTurnStart':
      return (effect.sourceSeatDisplayNumber ?? displaySeat(effect.sourceSeat, order)) + ' 号位下个回合开始时失效'
    case 'CurrentTurnEnd': return '本回合结束时失效'
    case 'PlayPhaseEnd': return '本出牌阶段结束时失效'
    case 'ConsumedOrTurnEnd': return '下次符合条件的用牌后失效，最迟持续至本回合结束'
    case 'AffectedNextTurnEnd': return '该角色实际回合结束时清除'
    case 'AffectedNextTurn': return '该角色下个回合生效'
    case 'RuleCleared': return '状态解除或消耗后移除'
  }
}

type SkillView = { p: PlayerSnapshot; progress?: RoomView['skillProgress'] }

function SkillDetails({skillId, description, p, progress}: SkillView & { skillId?: string | null; description:string }) {
  const status = skillId ? p.skillRuntimeStates?.find(s => s.skillId === skillId) : null
  const current = skillId ? progress?.find(item => item.contentId === skillId) : null
  return <>{current?.description || description}
    {current?.progressText && <small> · {current.progressText}</small>}
    {current?.stateText && <small> · {current.stateText}</small>}
    {status?.isAcquired && <small> · 后天获得</small>}
    {status?.usages.map((u,i) => u.count > 0 && <small key={i}> · {scopeNames[u.scope]}已用 {u.count} 次</small>)}
    {status?.polarity && <small> · {status.polarity === 'Yang' ? '阳' : '阴'}</small>}
  </>
}

function Skills({general, p, slot, progress, tactics}: SkillView & {
  general: KnownGeneral; slot: string; tactics?: {skillId?:string}[]
}) {
  const skills = general.skills.filter(s => {
    const id = s.id ?? s.contentId
    return !id || !tactics?.some(t => t.skillId === id)
  })
  if (!skills.length && general.skills.length) return null
  return <section className="skill-group">
    <h3>{slot} {general.name}{!general.revealed && ' · 暗置'}</h3>
    {skills.map((skill,i) => <p key={skill.id || i}><b>{skill.name}</b>
      <SkillDetails skillId={skill.id} description={skill.description} p={p} progress={progress}/></p>)}
  </section>
}

function InspectionRow({pile, catalog}: {pile: CardPile; catalog: CardText[]}) {
  const [selected, inspect] = useState<number>()
  const card = pile.cards.find(c => c.id === selected)
  const detail = card && !card.qinJudgmentSlot ? catalog.find(c => c.kind === card.kind) : undefined
  return <section className="pile-row">
    <h3>{pile.name} · {pile.count}{pile.private && !!pile.cards.length && <small>　仅自己可见</small>}</h3>
    {!!pile.cards.length && <div className="info-cards">{pile.cards.map(c =>
      <button type="button" key={c.id} title={cardLabel(c)} aria-label={cardLabel(c)} aria-pressed={c.id === selected}
        onClick={() => inspect(c.id === selected ? undefined : c.id)}><CardFace card={c}/>
        {c.qinJudgmentSlot && <small>琴 · 不判定</small>}
        {pile.recorded?.[c.id] && <small>记录 · {cardIndex.get(pile.recorded[c.id])?.displayName ?? '牌名'}</small>}</button>)}</div>}
    {card && <p><b>{cardLabel(card)}</b>{detail?.description}</p>}
  </section>
}

interface Props {
  player: PlayerSnapshot
  viewer: number
  name: string
  prefs: Preferences
  catalog: CardText[]
  game?: GameSnapshot
  view?: RoomView
  close: () => void
}

function GeneralLibraries({player, prefs, viewer, view}: Pick<Props,'player' | 'prefs' | 'viewer' | 'view'>) {
  const [roster, load] = useState<GeneralChoice[]>([])
  const mode = view?.room.modeId
  useEffect(() => {
    if (!mode) return
    let active = true
    api.modeGenerals(mode).then(all => { if (active) load(all) }).catch(() => {})
    return () => { active = false }
  }, [mode])
  return player.privateGeneralLibraries?.map((lib,i) => {
    const own = player.seat === viewer && lib.source.ownerSeat === viewer
    const shown = roster.find(g => g.id === lib.revealedGeneralId)
    const skill = shown?.skills.find(s => s.id === lib.declaredSkillId)
    const capability = player.skills?.find(s => s.id === lib.source.capabilitySkillId)
    return <section key={i}>
      <h3>{capability?.name}武将库 · {lib.count} 人</h3>
      <p>{lib.revealedGeneralId ? '展示 · ' + (shown?.name ?? lib.revealedGeneralId) : '尚未展示'}
        {skill && ' · ' + skill.name}{lib.factionId && ' · ' + factionName(lib.factionId)}
        {lib.gender && (lib.gender === 'Female' ? ' · 女' : ' · 男')}</p>
      {own && !!lib.generalIds?.length && <>
        <small>库内武将仅自己可见</small>
        <div className="library-portraits">{lib.generalIds.map(id => {
          const g = roster.find(item => item.id === id)
          return <span key={id}><img src={portrait(id,prefs.skins,g?.portraitKey)} alt=""/>{g?.name ?? id}</span>
        })}</div>
      </>}
    </section>
  })
}

export function PlayerInfo({player: p, viewer, name, prefs, catalog, game, view, close}: Props) {
  const {primary, secondary} = generals(p, viewer)
  const mine = p.seat === viewer
  const tactics = game?.wushuang
    ? mine || (p.isGeneralPublic && !p.identityConcealed) ? duelTactics(p,view?.wushuangTactics) : undefined
    : mine ? p.shanheTactics : undefined
  const revealed = affiliation(p, viewer, game, view?.room)
  const piles = playerPiles(p, viewer)
  const publicHand = p.viewerCanUseHand ? p.hand : p.hand.filter(c => c.publicHandOwnerSeat === p.seat)
  const faceRow = (name: string, cards?: CardSnapshot[], hidden = false) => {
    if (cards?.length) piles.push({name, cards, private: hidden, count: cards.length})
  }
  faceRow('装备区', p.equipment)
  faceRow('判定区', p.judgment)
  const notes = playerNotes(p,viewer,game)
  const marks = mine ? handNotes(game,p) : null
  faceRow(mine ? '手牌' : '可见手牌', mine ? p.hand.map(c =>
    marks?.has(c.id) ? {...c,skillMarkLabel:marks.get(c.id)} : c) : publicHand, mine)
  if (mine) {
    faceRow('私下查看', game?.privateRevealedCards, true)
    faceRow('展示中', game?.publicRevealedCards)
    faceRow('仁区', game?.benevolenceCards)
  }
  const declared = game?.cardDeclarations?.filter(c => c.ownerSeat === p.seat) ?? []
  const publicFlags = [
    p.isResting ? '休整中' : !p.isAlive && '阵亡', p.isChained && '连环', p.isFaceDown && '翻面',
    ...equipmentChanges(p), p.isJudgmentAreaAbolished && '判定区已废除',
    p.incomingDamageCap != null && '单次承伤上限 ' + p.incomingDamageCap,
    ...(p.markers ?? []).filter(m => m.count > 0).map(m => markerText(m).label),
  ].filter(Boolean)
  return <Modal title={displaySeat(p.seat, game?.tableOrder) + ' 号位 · ' + name} close={close}
    size={game?.wushuang ? 'ws-general-info' : ''}>
    <div className="info-head">
      {[primary, secondary].map((g, i) => g && <img key={i} src={portrait(g.id, prefs.skins, g.portraitKey)} alt={g.name}/>)}
      <section><h2>{seatTitle(p, viewer, game?.tableOrder)}</h2><Health p={p}/>
        <p>{revealed || '未公开'}　{(mine || p.isFactionRevealed) && game?.modeKind !== 'NationalWarLite' && factionName(p.factionId)}</p>
        <p>手牌 {p.handCount}{p.handLimit != null && ' / ' + p.handLimit}{!!p.armor && ' · 护甲 ' + p.armor}</p>
      </section>
    </div>
    <div className="general-copy player-copy">
      {p.role && revealed && rolesInfo[p.role] && <p>{rolesInfo[p.role]}</p>}
      {!!publicFlags.length && <p className="player-flags">{publicFlags.join('　')}</p>}
      {notes.map((n,i) => <p key={i}><b>{n.title}</b>{n.detail}</p>)}
      {!!tactics?.length && <section className="player-tactics">
        <h3>当前战法 · {tactics.length}</h3>
        {tactics.map((tactic, i) => <div key={tactic.id + ':' + i}>
          {'quality' in tactic ? tactic.icon : <TacticMark tactic={tactic}/>}<p><b>{tactic.name}</b>
            <SkillDetails skillId={tactic.skillId} description={tactic.description} p={p} progress={mine ? view?.skillProgress : undefined}/></p>
        </div>)}
      </section>}
      {primary && <Skills general={primary} slot={secondary ? '主将' : ''} p={p} tactics={tactics} progress={mine ? view?.skillProgress : undefined}/>}
      {secondary && <Skills general={secondary} slot="副将" p={p} tactics={tactics} progress={mine ? view?.skillProgress : undefined}/>}
      {p.activeEffects?.map((s,i) => {
        const expiry = effectTime(s, game?.tableOrder)
        return <p key={i}><b>{s.skillName}</b>{s.description}
          {s.remainingUses != null && <small> · 剩余 {s.remainingUses} 次</small>}
          {expiry && <small> · {expiry}</small>}</p>
      })}
      {p.originalHandEntities?.map(s => <p key={s.stateId}>{s.name} · 剩余 {s.remainingCount} 张</p>)}
      {!!p.privateGeneralLibraries?.length && <GeneralLibraries player={p} prefs={prefs} viewer={viewer} view={view}/>}
      {declared.map(c => {
        const visible = c.isRevealed ? c.revealedCard : mine ? c.ownerCost : undefined
        const kind = cardIndex.get(c.declaredKind)?.displayName ?? c.declaredKind
        return <section key={c.declarationId}>
          <h3>{c.actorSeat !== p.seat && '为 ' + displaySeat(c.actorSeat, game?.tableOrder) + ' 号位'}声明【{kind}】</h3>
          <p>{c.isRevealed ? '原牌已公开' : '原牌扣置中'}
          {!!c.targetSeats.length && ' · 目标 ' + c.targetSeats.map(s => displaySeat(s, game?.tableOrder) + ' 号位').join('、')}</p>
          {visible && <InspectionRow catalog={catalog} pile={{name:'原牌',cards:[visible],count:1,private:!c.isRevealed}}/>}
        </section>
      })}
      {piles.map((pile,i) => <InspectionRow key={pile.name + i} pile={pile} catalog={catalog}/>)}
    </div>
  </Modal>
}
