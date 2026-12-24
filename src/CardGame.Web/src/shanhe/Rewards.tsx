import { useState, type ReactNode } from 'react'
import { Coins, Heart } from 'lucide-react'
import { rewardText } from './rewardText'
import { drawnTactic, iconId } from './tacticArt'
import { cardIndex } from '../art'
import { CardFace } from '../CardFace'
import { Modal } from '../Controls'
import { SkillReplacement } from './SkillReplacement'
import { printedCard } from '../game/printedCard'
import { clean, useJourney } from './api'
import type { ShanheTactic } from '../game/protocol'
import type { Available, Command, Expedition, Purchase, Reward, Setup, StartingCard } from './protocol'

export function rewardKind(item: Reward | null, available?: Available) {
  if (item?.skillId) return '技能'
  if (item?.startingEquipment?.length) return '装备'
  if (item?.startingCards?.length) return '手牌'
  // A permanent bonus can also heal immediately, as in the local 整军 reward.
  if (item && (item.heal || item.gold || item.addSkillSlots) &&
    !available?.tactics.some(t => t.id === item.id)) return '补给'
  return '战法'
}

export function Mark({ name, icon, kind, face, id, lazy }: {
  name: string; icon?: number | null; kind?: string | null; face?: string; id?: string | null
  lazy?: boolean
}) {
  const { setup } = useJourney()
  const art = icon ?? (id && iconId(setup, id))
  if (face) return <img className="sh-icon sh-face" src={face} alt=""/>
  if (art) return <img className="sh-icon" src={'/art/Shanhe/' + art + '.png'} alt="" loading={lazy ? 'lazy' : undefined}/>
  if (kind) return <span className="sh-icon sh-card" aria-hidden="true"><CardFace kind={kind}/></span>
  return drawnTactic(id ?? '', 'sh-icon') ?? <span className="sh-icon sh-char">{clean(name).replace(/^.*·/, '')[0]}</span>
}
export const tacticName = (name: string) => name.replace(/^(战法|传习)\s*·\s*/, '')

export function tacticsFor(run: Expedition, setup: Setup, available?: Available): ShanheTactic[] {
  const rules = new Map(available?.tactics.map(t => [t.id, t]))
  return run.tactics.map(t => {
    const rule = rules.get(t.id)
    const icon = iconId(setup, t.id)
    return {
      id: t.id, name: tacticName(t.name), description: rewardText(rule?.description || t.description),
      skillId: t.tacticSkillId || t.campaignEconomy?.battleSkillId || undefined,
      rarity: rule?.rarity || t.rarity || 1, icon: icon ? '/art/Shanhe/' + icon + '.png' : undefined,
    }
  })
}

export function Emblem({ item, face, label }: { item: Reward | null; face?: string; label?: string }) {
  return <Mark name={item?.name ?? label ?? '策'} id={item?.id}
    kind={item?.startingCards?.[0]?.kind || item?.startingEquipment?.[0]?.kind} face={face}/>
}

function Cost({ gold, hp }: { gold: number; hp: number }) {
  return <span className="sh-cost">{gold > 0 && <><Coins size={15}/>{gold}</>}{hp > 0 && <><Heart size={14}/>{hp}</>}</span>
}

export function equipped(run: Expedition, kind: string) {
  const slot = cardIndex.get(kind)?.slot
  return slot ? run.startingEquipment.map(c => cardIndex.get(c.kind)).find(card => card?.slot === slot) : undefined
}

export function RewardInfo({ reward, summary = rewardText(reward.description) }: { reward: Reward; summary?: string }) {
  const { available, view: { run } } = useJourney()
  const cards = [...(reward.startingCards ?? []), ...(reward.startingEquipment ?? [])]
  const rule = rewardText(available?.tactics.find(t => t.id === reward.id)?.description ?? '')
  return <>
    {rule && !summary.includes(rule) && <p>{rule}</p>}
    {run && reward.skillId && <p>额外技能栏已用 {run.extraSkills.length} / {run.extraSkillSlots}。</p>}
    {run && !!reward.startingCards?.length && <p>额外初始手牌由 {run.startingCards.length} 张增至 {run.startingCards.length + reward.startingCards.length} 张。</p>}
    {run && reward.startingEquipment?.map(({ kind }) => {
      const slot = cardIndex.get(kind)?.slot
      if (!slot) return <p key={kind}>同一栏位的初始装备会被替换。</p>
      const current = equipped(run, kind)
      return <p key={kind} className="sh-slot-info">初始{slot}　{!current ? '当前为空' :
        current.kind === kind ? '已装备' : '将替换【' + current.displayName + '】'}</p>
    })}
    <CardRow title="" cards={cards}/>
    {Array.from(new Set(cards.map(c => c.kind))).map(kind => {
      const item = cardIndex.get(kind)
      return item && !summary.includes(item.description) && <p key={kind}><b>{item.displayName}</b>　{item.description}</p>
    })}
  </>
}

export function Choose({ run, command, reward, item, disabled, children, className, confirm }: {
  run: Expedition; command: Command; reward: Reward | null; item: Purchase
  disabled?: boolean; className: string; children: ReactNode; confirm?: string
}) {
  const { act, busy } = useJourney()
  const [replace, open] = useState(false)
  const [pending, select] = useState(false)
  const requires = item.requiresSkillReplacement
  const skills = run.extraSkills.filter(s => item.replaceableSkillIds.includes(s.id))
  const commit = async () => {
    if (requires) { select(false); open(true) }
    else if (await act(command)) select(false)
  }
  return <>
    <button className={className + ' grade-' + (reward?.rarity || 1)}
      disabled={busy || disabled || (requires && (!reward || !skills.length))} onClick={() => confirm ? select(true) : commit()}>
      {children}
      {requires && item.canPurchase && <small>{skills.length ? '需替换技能' : '没有可替换技能'}</small>}
    </button>
    {pending && confirm && <Modal title={confirm} close={() => select(false)}>
      <div className="sh-choice-preview">
        <div className="bar"><strong>{item.name}</strong><Cost gold={item.goldCost} hp={item.hpCost}/></div>
        {reward && <>
          {!reward.startingEquipment?.length && !reward.startingCards?.length && <Emblem item={reward}/>}
          <p>{rewardText(reward.description)}</p>
          <RewardInfo reward={reward}/>
        </>}
      </div>
      <div className="sh-actions"><button className="secondary" onClick={() => select(false)}>重新选择</button>
        <button className="primary" disabled={busy} onClick={commit}>
          确认购买
        </button></div>
    </Modal>}
    {replace && reward && <SkillReplacement run={run} command={command}
      reward={reward} item={item} close={() => open(false)}/>}
  </>
}

export function CardRow({ title, cards }: { title: string; cards: StartingCard[] }) {
  if (!cards.length) return null
  return <>{title && <h3>{title}</h3>}
    <div className="sh-card-row">{cards.map((card, index) => <div key={index} title={cardIndex.get(card.kind)?.description}>
      <CardFace card={printedCard(card, index)}/>
    </div>)}</div>
  </>
}
