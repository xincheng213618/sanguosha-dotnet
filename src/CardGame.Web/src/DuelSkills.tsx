import { useEffect, useState } from 'react'
import { Lock, Sword } from 'lucide-react'
import { TacticIcon } from './BattleMarket'
import sword from './effects/duel-opening.webp'
import type { GameSnapshot, GeneralSkill, PlayerSnapshot, RoomView } from './game/protocol'
import type { Decision } from './game/useDecision'
import './duel-skills.css'

// Keep this state across the shop → table transition. Reconnecting directly
// to a live table or closing a shop preview must not start another intro.
export function useDuelOpening(game:GameSnapshot, enabled:boolean) {
  const [armed, arm] = useState(false)
  const shop = game.wushuang
  const preparing = game.turnNumber === 0 && (shop?.phase === 'OpeningTactic' || !!shop?.waitingForShop)
  const finished = !shop || game.turnNumber > 1 || game.status === 'Completed'
  useEffect(() => {
    if (!enabled || finished) arm(false)
    else if (preparing && !window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
      const preload = new Image()
      preload.src = sword
      arm(true)
    }
  },[preparing,enabled,finished])
  if (!enabled || !armed || finished || game.turnNumber !== 1 || shop?.phase !== 'Closed' || shop.waitingForShop)
    return null
  return <div className="duel-opening" aria-hidden="true">
    <img src={sword} alt="" draggable={false} onAnimationEnd={() => arm(false)} onError={() => arm(false)}/>
  </div>
}

// The room catalog covers both seats. Only the opponent's public snapshot
// identifies owned tactics and occupied slots, never our own shop or log.
export function DuelSkills({player, tactics, inspect}: {
  player: PlayerSnapshot; tactics: RoomView['wushuangTactics']; inspect: () => void
}) {
  if (!player.isGeneralPublic || player.identityConcealed) return null
  const extra = new Set(player.wushuangExtraSkillIds)
  const originals: GeneralSkill[] = []
  const acquired: GeneralSkill[] = []
  for (const skill of player.skills ?? []) {
    const id = skill.id ?? skill.contentId
    if (id?.startsWith('wushuang:tactic-')) continue
    if (id && extra.has(id)) acquired.push(skill)
    else originals.push(skill)
  }
  const free = player.wushuangFreeSkillSlots ?? 0
  const owned = player.wushuangTacticIds ?? []
  if (!originals.length && !acquired.length && !free && !owned.length) return null

  function skillButton(skill: GeneralSkill) {
    const locked = skill.tags?.includes('Locked')
    const Mark = locked ? Lock : Sword
    const label = (locked ? '锁定技 ' : '技能 ') + skill.name
    return <button type="button" key={skill.id ?? skill.contentId ?? skill.name} className="duel-skill"
      aria-label={'查看' + label} title={label + '\n' + skill.description} onClick={inspect}>
      <Mark aria-hidden="true"/><span>{skill.name}</span>
    </button>
  }
  return <section className="duel-skills" aria-label="对手技能和战法">
    <div className="duel-skill-rows">
      {!!originals.length && <div className="duel-skill-row">{originals.map(skillButton)}</div>}
      {(free > 0 || !!acquired.length) && <div className="duel-skill-row" role="group" aria-label="额外技能">
        {Array.from({length:free}, (_, i) => <span key={i} className="duel-skill" title="空余技能槽">空</span>)}
        {acquired.map(skillButton)}
      </div>}
    </div>
    <DuelTactics ids={owned} tactics={tactics} inspect={inspect}/>
  </section>
}

export function DuelTactics({ids,tactics,inspect,d}: {
  ids:number[]; tactics:RoomView['wushuangTactics']; inspect:()=>void; d?:Decision
}) {
  if (!ids.length) return null
  const selected = d?.selectedSkillId ?? d?.prompt?.skillPrompt?.skillId
  return <div className="duel-skill-tactics">
    {ids.map(id => {
      const tactic = tactics?.find(t => t.id === id)
      const skill = 'wushuang:tactic-' + id
      const usable = !!d?.railSkills.has(skill) && !d.disabled
      const name = tactic?.name ?? '战法 ' + id
      return <button type="button" key={id} onClick={usable ? () => d!.selectSkill(skill) : inspect}
        data-quality={tactic?.quality} aria-label={(usable ? '发动战法 ' : '查看战法 ') + name}
        aria-pressed={selected === skill || usable ? selected === skill : undefined}>
        <TacticIcon id={id} quality={tactic?.quality ?? 1}/><span>{name}</span>
      </button>
    })}
  </div>
}
