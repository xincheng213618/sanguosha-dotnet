import { useState } from 'react'
import { Search } from 'lucide-react'
import { cardIndex, numerals, portrait } from '../art'
import { CardFace } from '../CardFace'
import { cardPip } from '../game/materials'
import type { ShanheTactic } from '../game/protocol'
import { clean, ranks, rankRules, rarity, useJourney } from './api'
import type { Expedition, StartingCard } from './protocol'
import { Mark, tacticName, tacticsFor } from './Rewards'
import { rewardText } from './rewardText'
import { printedCard } from '../game/printedCard'
import './Inventory.css'

export function useLoadout(run: Expedition) {
  const { setup, profile, view, available } = useJourney()
  const hero = setup.generals.find(g => g.id === run.playerGeneralId)
  const player = view.battle?.game?.players.find(p => p.seat === view.battle?.viewerSeat)
  const rank = run.playerRank - 1
  const rebirth = run.playerRank === 5 ? (run.rebirthUsed ? '（已使用）' : '（可用）') : ''
  // Rank five supplies its own skill for this journey. It does not occupy a learnable slot.
  const skills = [
    ...(hero?.skills ?? []).map(skill => ({ ...skill, source: '自带技能', spent: false })),
    ...(run.playerRank === 5 ? [{
      id: 'shanhe:rank-five-rebirth', name: '重生', source: '五阶特质', spent: run.rebirthUsed,
      description: '濒死时，可将体力回复至 5 点并摸 5 张牌。每次征程限一次。',
    }] : []),
    ...run.extraSkills.map(skill => ({ ...skill, source: '已学技能', spent: false })),
  ]
  return {
    hero, portraitUrl: portrait(run.playerGeneralId, profile.prefs.skins, hero?.portraitKey),
    rankName: numerals[rank] + '阶 · ' + ranks[rank] + rebirth, rankRule: rankRules[rank],
    hp: player?.hp ?? run.hp, maxHp: player?.maxHp ?? run.maxHp,
    skills, tactics: tacticsFor(run, setup, available),
  }
}

export function BonusLine({ run }: { run: Expedition }) {
  const signed = (value: number) => (value >= 0 ? '+' : '') + value
  return <>总加成　体力上限 {signed(run.bonuses.maxHp)}　起手 {signed(run.bonuses.initialHand)}　摸牌 {signed(run.bonuses.draw)}　出杀 {signed(run.bonuses.slash)}</>
}

export function CompanionRules({ member }: { member: Expedition['companions'][number] }) {
  return <>
    <small>{member.source || '同行队友'}<i> · </i><span>基础体力 {member.baseHp}</span></small>
    <div className="sh-companion-rules">{member.skills.map(skill =>
      <p key={skill.id ?? skill.name}><b>{skill.name}</b>　{rewardText(skill.description)}</p>)}</div>
    {member.story && <p className="sh-companion-story"><small>招募说明</small><br/>{member.story}</p>}
  </>
}

export function TacticSeal({ item }: { item: ShanheTactic }) {
  return <span className={'sh-tactic-seal grade-' + (item.rarity || 1)}
    style={{ backgroundImage: 'url(/art/Wushuang/rogue_zhanfa_bg_' + (item.rarity || 1) + '.png)' }}>
    <Mark id={item.id} name={item.name}/>
  </span>
}

function TacticEntry({ item, count }: { item: ShanheTactic; count?: number }) {
  return <article className={'sh-tactic-entry grade-' + (item.rarity || 1)}>
    <TacticSeal item={item}/>
    <div>
      <header><b>{tacticName(item.name)}</b><small>{rarity[item.rarity || 1]}
        {count ? ' · 已获得' + (count > 1 ? ' ×' + count : '') : ''}</small></header>
      <p>{rewardText(item.description)}</p>
    </div>
  </article>
}

export function TacticAtlas({ run }: { run?: Expedition }) {
  const { setup, available, selection } = useJourney()
  const [query, search] = useState('')
  const [grade, filter] = useState(0)
  const [page, turn] = useState(0)
  const [ownedOnly, owned] = useState(false)
  if (!available) return <section className="sh-tactic-atlas"><p role="status">正在整理战法…</p></section>
  const counts = new Map<string, number>()
  for (const item of run?.tactics ?? []) counts.set(item.id, (counts.get(item.id) ?? 0) + 1)
  const catalog = new Map(available.tactics.map(t => [t.id, t]))
  if (run) for (const item of tacticsFor(run, setup, available)) catalog.set(item.id, item)
  const edition = setup.editions.find(e => e.id === selection.edition)
  const term = query.trim().toLowerCase()
  const matches = [...catalog.values()].filter(t => (!grade || (t.rarity || 1) === grade) &&
    (!ownedOnly || counts.has(t.id)) && (!term || (t.name + rewardText(t.description)).toLowerCase().includes(term)))
  const pages = Math.max(1, Math.ceil(matches.length / 12))
  const index = Math.min(page, pages - 1)
  return <section className="sh-tactic-atlas">
    <header>
      <div className="sh-pack-tabs">{['全部', ...rarity.slice(1)].map((title, i) =>
        <button key={i} aria-pressed={grade === i} onClick={() => { filter(i); turn(0) }}>{title}</button>)}
        {run && <button aria-pressed={ownedOnly} onClick={() => { owned(!ownedOnly); turn(0) }}>本次已获得</button>}
      </div>
      <label className="sh-tactic-find"><Search size={16}/>
        <input type="search" aria-label="搜索战法" placeholder="搜索名称或效果" value={query}
          onChange={event => { search(event.target.value); turn(0) }}/></label>
    </header>
    <div key={index + ':' + grade + ':' + ownedOnly + ':' + term} className="sh-tactic-list">
      {matches.slice(index * 12, index * 12 + 12).map(t =>
        <TacticEntry key={t.id} item={t} count={counts.get(t.id)}/>)}
      {!matches.length && <p className="sh-pack-empty">没有符合条件的战法</p>}
    </div>
    <footer>
      <small>{clean(edition?.name || run?.campaignName || '')}　{matches.length} 项</small>
      <button aria-label="上一页" disabled={index === 0} onClick={() => turn(index - 1)}/>
      <span aria-live="polite">{index + 1} / {pages}</span>
      <button aria-label="下一页" disabled={index + 1 >= pages} onClick={() => turn(index + 1)}/>
    </footer>
  </section>
}

function GearList({ title, cards }: { title: string; cards: StartingCard[] }) {
  return cards.length > 0 && <section>
    <h3>{title} · {cards.length}</h3>
    <div className="sh-pack-cards">{cards.map((row, i) => {
      const card = printedCard(row, i)
      return <article key={i}>
        <CardFace card={card}/>
        <div><b>{card.displayName}　{cardPip(card)}</b><p>{cardIndex.get(card.kind)?.description}</p></div>
      </article>
    })}</div>
  </section>
}

function Party({ run }: { run: Expedition }) {
  const { profile } = useJourney()
  const { portraitUrl, hp, maxHp, rankName, rankRule, skills, tactics } = useLoadout(run)
  return <section className="sh-pack-content">
    <div className="sh-pack-hero">
      <img alt="" src={portraitUrl}/>
      <div>
        <header><b>{run.playerName}</b>　{rankName}　体力 {hp}/{maxHp}</header>
        <p><BonusLine run={run}/></p>
        <details><summary>将阶特权</summary>{rankRule}</details>
      </div>
    </div>
    <h3>武将技能　·　额外技能 {run.extraSkills.length}/{run.extraSkillSlots}
      {!!run.lockedSkillSlots && <small>　待解锁 {run.lockedSkillSlots} 栏</small>}</h3>
    <div className="sh-pack-skills">{skills.map(s => <article key={s.id ?? s.name}>
      <header><b>{s.name}</b>　<small>{s.source}{s.spent && ' · 已使用'}</small></header>
      <p>{rewardText(s.description)}</p></article>)}</div>
    {!!run.companions.length && <><h3>同行伙伴 · {run.companions.length}</h3>
      <div className="sh-pack-party">{run.companions.map((member, i) => <article key={i}>
        <img alt="" src={portrait(member.id, profile.prefs.skins, member.portraitKey)}/>
        <div><b>{member.name}</b>　<CompanionRules member={member}/></div>
      </article>)}</div></>}
    {!!tactics.length && <><h3>战法 · {tactics.length}</h3>
      <div className="sh-tactic-list">{tactics.map((item, i) => <TacticEntry key={i} item={item}/>)}</div></>}
    <GearList title="初始手牌" cards={run.startingCards}/>
    <GearList title="初始装备" cards={run.startingEquipment}/>
  </section>
}

function Schools({ run }: { run: Expedition }) {
  const { view } = useJourney()
  return <section className="sh-pack-content">
    {view.battle && run.liveMarket && <p>{run.liveSchools ? '已计入本场购买的战法，战斗胜利后保留。' :
      '当前显示本场出征时的流派进度，胜利后计入战中购买的战法。'}</p>}
    <div className="sh-pack-schools">{run.schools.map(row => <article key={row.school.id}>
      <header><b>{row.school.name}</b><small>{row.isComplete ? '已集齐' : '收集中'}</small></header>
      <div>{row.school.requirements.map((quantity, i) => quantity > 0 &&
        <span key={i} className={'grade-' + (i + 1)}>{rarity[i + 1]} {row.ownedCounts[i]} / {quantity}</span>)}</div>
      <p>{rewardText(row.school.description)}</p>
    </article>)}</div>
    {!run.schools.length && <p className="sh-pack-empty">本篇章没有战法流派</p>}
  </section>
}

export function Inventory({ run }: { run: Expedition }) {
  const [tab, show] = useState('当前队伍')
  return <div className="sh-inventory">
    <nav className="sh-pack-tabs" aria-label="行囊分类">
      {['当前队伍', '战法流派', '战法图鉴'].map(item =>
        <button key={item} aria-pressed={tab === item} onClick={() => show(item)}>{item}</button>)}
    </nav>
    {tab === '战法图鉴' ? <TacticAtlas run={run}/> : tab === '战法流派' ? <Schools run={run}/> : <Party run={run}/>}
  </div>
}
