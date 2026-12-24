import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import { ArrowLeft } from 'lucide-react'
import { cardIndex, portrait } from '../art'
import { CardFace } from '../CardFace'
import { printedCard } from '../game/printedCard'
import { Inspect } from './Inspect'
import { SkillReplacement } from './SkillReplacement'
import { clean, useJourney } from './api'
import type { Available, Category, Command, Expedition, Reward } from './protocol'
import { Emblem, equipped, rewardKind, tacticName } from './Rewards'
import { rewardText } from './rewardText'
import './Spoils.css'

type Boss = NonNullable<Expedition['bossRewardSummary']>
type Group = Boss['groups'][number]
type Option = Expedition['nodeChoices'][number]
type Offer = {
  heading: string; name: string; art: ReactNode; description: string
  quality?: number; note?: string; disabled?: string; command: Command; reward?: Reward | null
}

const loot = '/art/Wushuang/rogue_'
const field = '/art/Shanhe/'
const coin = field + 'Encounter/14021801.png'
const categories: Record<Category, string> = { Skill: '技能', Tactic: '战法', Supply: '补给', Card: '卡牌' }
const icons: Record<string, number> = { 战法: 2, 技能: 3, 卡牌: 4, 手牌: 4, 装备: 4 }
const headings: Record<string, string> = { 技能: 'skill', 战法: 'zhanfa', 卡牌: 'card', 手牌: 'card', 装备: 'card' }

function PrizeArt({ reward }: { reward: Reward }) {
  if (reward.skillId) return <span className="spoils-skill">{tacticName(reward.name)}</span>
  const card = reward.startingCards?.[0] ?? reward.startingEquipment?.[0]
  if (card) return <span className="sh-icon sh-card"><CardFace card={printedCard(card, 0)}/></span>
  return <Emblem item={reward}/>
}

function describe(run: Expedition, reward: Reward, available?: Available) {
  const text = rewardText(available?.tactics.find(t => t.id === reward.id)?.description || reward.description)
  const equipment = reward.startingEquipment ?? []
  const rules = [...equipment, ...reward.startingCards ?? []].map(card => cardIndex.get(card.kind)?.description)
  const changes = equipment.map(card => equipped(run, card.kind)).map(old => old && '替换【' + old.displayName + '】')
  return [text, ...rules.filter(rule => rule && !text.includes(rule)), ...changes].filter(Boolean).join('\n')
}

function price(n: Option) {
  return [n.goldCost > 0 && n.goldCost + '铜币', n.hpCost > 0 && n.hpCost + '体力'].filter(Boolean).join('、')
}

function blocked(run: Expedition, n: Option) {
  if (n.goldCost > run.gold) return '铜币不足'
  if (n.hpCost > 0 && n.hpCost >= run.hp) return '体力不足'
  if (n.companion && run.companions.some(c => c.id === n.companion)) return '已加入'
}

function needsSlot(run: Expedition, reward?: Reward | null) {
  return !!reward?.skillId && run.phase !== 'OpeningSkillDraft' &&
    run.extraSkills.length >= run.extraSkillSlots + reward.addSkillSlots
}

function readCard(event: KeyboardEvent<HTMLButtonElement>) {
  if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return
  const text = event.currentTarget.querySelector<HTMLElement>('.spoils-description')
  if (text && text.scrollHeight > text.clientHeight) {
    const pages: Record<string, number> = {
      PageDown: text.scrollTop + text.clientHeight, PageUp: text.scrollTop - text.clientHeight,
      Home: 0, End: text.scrollHeight,
    }
    if (Object.hasOwn(pages, event.key)) {
      event.preventDefault()
      text.scrollTop = pages[event.key]
      return
    }
  }
  if (event.key !== 'ArrowRight' && event.key !== 'ArrowLeft') return
  const row = event.currentTarget.closest('.spoils-row')!
  const cards = Array.from(row.querySelectorAll<HTMLButtonElement>('button:enabled'))
  const next = cards.indexOf(event.currentTarget) + (event.key === 'ArrowRight' ? 1 : -1)
  event.preventDefault()
  cards[(next + cards.length) % cards.length].focus()
}

function Rule({ text }: { text: string }) {
  const ref = useRef<HTMLSpanElement>(null)
  useLayoutEffect(() => {
    const area = ref.current!
    const measure = () => area.toggleAttribute('data-more', area.scrollHeight - area.scrollTop > area.clientHeight + 1)
    const observer = new ResizeObserver(measure)
    observer.observe(area)
    observer.observe(area.firstElementChild!)
    area.addEventListener('scroll', measure)
    return () => {
      observer.disconnect()
      area.removeEventListener('scroll', measure)
    }
  }, [])
  return <span className="spoils-description" ref={ref} tabIndex={-1}><span>{text}</span></span>
}

function CardFrame({ quality = 1, heading, name, art, description, note, active, choose, disabled }: {
  quality?: number; heading: string; name: string; art: ReactNode; description: string; note?: string
  active?: boolean; choose?: () => void; disabled?: boolean
}) {
  const grade = Math.min(4, Math.max(quality, 1))
  const body = <>
    <img src={loot + 'award_quality_bg_' + grade + '.png'} className="spoils-frame" alt=""/>
    <span className="spoils-heading"><img src={loot + 'award_type_icon_' + (icons[heading] ?? 0) + '.png'} alt=""/>{heading}</span>
    <span className="spoils-art">{art}</span>
    {name && <span className="spoils-name" style={{ backgroundImage: 'url(' + loot + 'award_name_bg_' + grade + '.png)' }}>{name}</span>}
    <span className="spoils-body">
      {description && <Rule text={description}/>}
      {note && <span className="spoils-note">{note}</span>}
    </span>
  </>
  return choose
    ? <button className="spoils-card" aria-pressed={active} disabled={disabled} onKeyDown={readCard}
        onClick={choose} aria-label={[heading, name, description, note].filter(Boolean).join('，')}>{body}</button>
    : <div className="spoils-card">{body}</div>
}

function ChoiceTitle({ title, picture, prompt, back }: {
  title: string; picture?: string; prompt?: string; back?: () => void
}) {
  return <header className="spoils-title">
    <h2>{picture ? <img alt={title} src={picture}/> : title}</h2>
    {prompt && <p>{prompt}</p>}
    {back && <button onClick={back}><ArrowLeft/>返回奖励总览</button>}
  </header>
}

function Pick({ run, offers, title, picture, prompt, back }: {
  run: Expedition; offers: Offer[]; title: string; picture?: string; prompt?: string; back?: () => void
}) {
  const { act, busy } = useJourney()
  const [id, select] = useState<string>()
  const [replace, show] = useState<string>()
  // A market purchase may remove the selected offer while the user is browsing.
  // Always resolve the key against the current, server-supplied options.
  const current = offers.find(o => (o.command.id ?? '$skip') === id && !o.disabled)
  const selected = !!current
  useEffect(() => {
    if (!selected && !back) return
    const cancel = (event: globalThis.KeyboardEvent) => {
      // A nested shop, details or replacement dialog consumes its own Escape.
      if (event.key !== 'Escape' || event.defaultPrevented || event.isComposing || document.querySelector('dialog[open]')) return
      event.preventDefault()
      if (busy || event.repeat) return
      if (selected) select(undefined)
      else back?.()
    }
    window.addEventListener('keydown', cancel)
    return () => window.removeEventListener('keydown', cancel)
  }, [selected, busy, back])
  const label = current?.command.operation === 'skip' ? '确认折换' : run.currentKind === 'Camp' ? '确认休整'
    : run.rewardCategories.length ? '确认类别' : '确认领取'
  return <section className="sh-spoils" aria-label={title}>
    <ChoiceTitle title={title} picture={picture} prompt={prompt} back={back}/>
    <div className="spoils-row">{offers.map(offer => {
      const key = offer.command.id ?? '$skip'
      const active = current === offer
      const toggle = () => select(active ? undefined : key)
      if (offer.command.operation === 'skip') return <button key={key} className="spoils-skip"
        aria-label={offer.name} aria-pressed={active} onClick={toggle} onKeyDown={readCard} disabled={busy}>
        <span>放弃</span><small><img src={coin} alt=""/>{offer.note}</small>
      </button>
      return <CardFrame {...offer} key={key} active={active} choose={toggle}
        disabled={busy || !!offer.disabled} note={offer.disabled ?? (needsSlot(run, offer.reward) ? '需替换技能' : offer.note)}/>
    })}</div>
    <div className="spoils-actions">
      <button className="spoils-ok" disabled={busy || !current} aria-label={label} title={label}
        onClick={() => {
          if (!current) return
          if (needsSlot(run, current.reward)) show(id)
          else void act(current.command)
        }}>确定</button>
    </div>
    {current?.reward && replace === id && <SkillReplacement run={run} reward={current.reward}
      command={current.command} close={() => show(undefined)}/>}
  </section>
}

function Camp({ run }: { run: Expedition }) {
  const paired = run.nodeChoices.length === 2 && run.nodeChoices.every(n => n.rewardId?.startsWith('chapter-rest-'))
  const options = paired ? [...run.nodeChoices].sort((a,b) =>
    (b.reward?.bonuses?.maxHp ?? 0) - (a.reward?.bonuses?.maxHp ?? 0)) : run.nodeChoices
  const offers: Offer[] = options.map(n => {
    const draw = !!n.reward?.bonuses?.draw
    return {
      command: { operation: 'choice', id: n.id }, reward: n.reward, heading: '道具', quality: 2,
      name: paired ? n.name.replace('摸牌数', '摸牌') : n.name,
      art: <img alt="" src={field + (draw ? 'reward_mopai.png' : 'reward_tili.png')}/>,
      description: paired ? '当前为 ' + (draw ? run.bonuses.draw + 2 : run.maxHp) : rewardText(n.description),
      note: price(n), disabled: blocked(run, n),
    }
  })
  return <Pick run={run} title="营地" picture={field + 'rogue__camp_title.png'} prompt="可以任选一项奖励获得" offers={offers}/>
}

function Offers({ run, group, back }: { run: Expedition; group?: Group; back?: () => void }) {
  const { available } = useJourney()
  const opening = run.phase === 'OpeningSkillDraft'
  const rewards = group?.offers ?? (opening ? run.openingSkillOffers : run.rewardOffers)
  const offers: Offer[] = rewards.map(reward => ({
    command: { operation: group ? 'boss' : opening ? 'opening' : 'reward', id: reward.id, group: group?.id },
    reward, name: tacticName(reward.name), quality: reward.rarity, heading: rewardKind(reward, available),
    art: <PrizeArt reward={reward}/>, description: describe(run, reward, available),
    disabled: needsSlot(run, reward) && !run.extraSkills.length ? '没有可替换技能' : undefined,
  }))
  const kind = offers[0]?.heading
  const picture = offers.every(o => headings[o.heading] === headings[kind]) && headings[kind]
  if (group ? group.canSkip : !opening && run.canSkipReward) {
    const gold = group?.skipGold ?? run.rewardSkipGold
    offers.push({ command: { operation: 'skip', group: group?.id }, name: '放弃奖励 · 获得 ' + gold + ' 铜币',
      heading: '放弃', art: null, description: '', note: '+' + gold })
  }
  return <Pick run={run} title={opening ? '选择初始技能' : picture ? (picture === 'card' ? '卡牌' : kind) + '选择' : '奖励'}
    picture={loot + (picture ? 'select_' + picture + '_title.png' : 'award_title.png')}
    prompt={group?.name} back={back} offers={offers}/>
}

function BossRewards({ run, boss }: { run: Expedition; boss: Boss }) {
  const { act, busy } = useJourney()
  const [id, select] = useState<string>()
  const group = boss.groups.find(g => g.id === id && !g.isResolved)
  if (group) return <Offers run={run} key={group.id} group={group} back={() => select(undefined)}/>
  const remaining = boss.groups.filter(g => !g.isResolved).length
  const next = boss.isBonusOnly ? '继续行军' : run.chapterNumber < 3 ? '进入下一章' : '完成征程'
  return <section className="sh-spoils" aria-label={boss.title}>
    <ChoiceTitle title="奖励" picture={loot + 'award_title.png'}
      prompt={remaining ? '请选择奖励，还剩 ' + remaining + ' 组' : '确认后' + next}/>
    <div className="spoils-row">
      {!boss.isBonusOnly && boss.fixedGold > 0 && <CardFrame name={'铜币+' + boss.fixedGold} heading="道具"
        art={<img alt="" src={coin}/>} description=""/>}
      {boss.groups.map(g => {
        const chosen = g.selectedReward
        if (!g.isResolved) return <button className="spoils-group" key={g.id} onClick={() => select(g.id)}
          disabled={busy} onKeyDown={readCard} aria-label={g.name + '，' + g.offers.length + ' 选一'}>
          <span aria-hidden="true">＋</span>
          <b>{g.name}</b>
          <small>{g.offers.length} 选一</small>
          <span className="spoils-previews">{g.offers.slice(0, 3).map(r => <PrizeArt key={r.id} reward={r}/>)}</span>
        </button>
        return <CardFrame key={g.id} heading={chosen ? rewardKind(chosen) : '道具'}
          quality={chosen?.rarity ?? Math.max(1, ...g.offers.map(r => r.rarity || 1))}
          name={chosen ? tacticName(chosen.name) : g.isSkipped ? '铜币+' + g.skipGold : '暂无奖励'}
          art={chosen ? <PrizeArt reward={chosen}/> : g.isSkipped && <img alt="" src={coin}/>}
          description={chosen ? describe(run, chosen) : g.isSkipped ? '已折换' : '已处理'}/>
      })}
      {!boss.isBonusOnly && boss.skillSlots > 0 && <CardFrame name={'技能槽+' + boss.skillSlots} heading="道具" quality={2}
        art={<img alt="" src={field + 'reward_tili.png'}/>} description=""/>}
    </div>
    <div className="spoils-actions">
      <button className="spoils-ok" aria-label="确认结算" disabled={busy || !boss.canConfirm}
        onClick={() => act({ operation: 'confirm' })}>确定</button>
    </div>
  </section>
}

function StoryOption({ run, choice: n }: { run: Expedition; choice: Option }) {
  const { act, busy, profile, setup, available } = useJourney()
  const [replace, show] = useState(false)
  const reward = n.reward
  const guide = n.companionInfo ?? setup.generals.find(g => g.id === n.companion)
  const [action, detail] = n.name.split(' · ')
  const title = n.id.startsWith('story-skill:') ? '请教技艺' : n.id.startsWith('story-tactic:') ? '讨教战法' : action
  const copper = !!reward?.gold && !reward.skillId && !reward.tacticSkillId
  const effect = n.companion ? '获得' + (detail ?? '帮手') : copper ? '获得' + reward.gold + '铜币'
    : n.battleNodeId ? '进入' + (detail ?? '战斗') : reward ? '获得' + rewardKind(reward, available) : '继续行军'
  const cost = price(n)
  const replacement = needsSlot(run, reward)
  const issue = blocked(run, n) || (replacement && !run.extraSkills.length ? '技能槽已满' : '')
  const command: Command = { operation: 'choice', id: n.id }
  const name = guide?.name ?? (reward ? tacticName(reward.name) : title)
  const text = rewardText(n.description) || (reward ? describe(run, reward, available) : '')
  const art = n.companion ? <span className="story-helper">
    <img src={portrait(n.companion, profile.prefs.skins, guide?.portraitKey)} alt={guide?.name ?? name}/>
    {guide && <><b>{guide.name}</b><span>{Array.from({ length: guide.baseHp }, (_,i) => <i key={i}/>)}</span></>}
  </span> : n.battleNodeId ? <img src={field + 'Map/rogue_event_icon3.png'} alt="战斗"/> :
    copper ? <span className="story-money"><img src={coin} alt="铜币"/><b>{reward.gold}</b></span> :
      reward ? <PrizeArt reward={reward}/> : <span>{action}</span>
  return <article className="story-option">
    <h3>{title}</h3>
    <p>{effect}</p>
    <div className="story-preview">
      <Inspect className="story-art" title={'查看' + name + '详情'} details={<>
        <b>{name}{guide && '　基础体力 ' + guide.baseHp}</b>
        {guide?.skills.length ? <>
          {guide.skills.map(s => <p key={s.id ?? s.name}><b>{s.name}</b>　{rewardText(s.description)}</p>)}
          <p>后续战斗中助战，满员时暂不参战。</p>
        </> : <p>{text || effect}</p>}
      </>}>{art}</Inspect>
    </div>
    <small className={issue ? 'blocked' : cost ? 'price' : ''}>
      {issue || cost || (replacement ? '需替换技能' : copper || n.battleNodeId ? '' : '免费')}
    </small>
    <button className="story-select" disabled={busy || !!issue} aria-label={['选择' + title, effect, name !== title && name, issue || cost].filter(Boolean).join('，')}
      onClick={() => { if (replacement) show(true); else void act(command) }}>选择</button>
    {replace && reward && <SkillReplacement run={run} command={command} reward={reward} close={() => show(false)}/>}
  </article>
}

function Story({ run }: { run: Expedition }) {
  const { busy, act } = useJourney()
  const title = run.currentStoryEventName || clean(run.currentName || '奇遇')
  const narrator = /投名状|同行相助/.test(title) ? 'envoy' : /箭落锦袍|商/.test(title) ? 'trader'
    : /知己|乡音|出征|会盟|杯酒/.test(title) ? 'courier' : 'scholar'
  return <section className="sh-spoils story-scene" aria-label={title}>
    <div className="story-stage">
      <div className="story-guide">
        <span className={'story-sprite ' + narrator}/>
        <h2>奇<span>遇</span></h2>
        <strong>{title}</strong>
      </div>
      <div className="story-panel">
        <p className="story-text">{run.storyText}</p>
        <div className="story-options">
          {run.nodeChoices.map(n => <StoryOption key={n.id} choice={n} run={run}/>)}
          {!run.nodeChoices.length && <button className="spoils-ok" disabled={busy}
            onClick={() => act({ operation: 'choice', id: '$leave' })}>继续前行</button>}
        </div>
      </div>
    </div>
  </section>
}

export function Decision({ run }: { run: Expedition }) {
  const key = run.currentNodeId ?? run.phase
  if (run.bossRewardSummary) return <BossRewards key={key} run={run} boss={run.bossRewardSummary}/>
  if (run.phase === 'NodeChoice') {
    if (run.currentKind === 'Camp' && run.nodeChoices.length) return <Camp key={key} run={run}/>
    return <Story key={key} run={run}/>
  }
  if (run.rewardCategories.length) return <Pick key={key} run={run} title="选择奖励类别"
    prompt="确认后从该类奖励中选择一项" offers={run.rewardCategories.map(category => ({
      command: { operation: 'category', id: category }, heading: categories[category], quality: 2,
      name: categories[category] + '奖励', art: <img src={loot + 'award_type_icon_' + (icons[categories[category]] ?? 0) + '.png'} alt=""/>,
      description: '类别确认后不能更换',
    }))}/>
  return <Offers key={key} run={run}/>
}

export function Settlement({ run, leave, book }: { run: Expedition; leave: () => void; book?: () => void }) {
  const { act, busy, view } = useJourney()
  const won = run.phase === 'Won'
  return <section className="sh-spoils sh-ending">
    <div className="ending-scroll">
      <p>{run.campaignName}</p>
      <h2><span>{won ? '胜利' : '征程结束'}</span></h2>
      <p>{run.endingText || run.storyText}</p>
      {run.completionBooks > 0 && <div className="ending-prize">
        <span>通关<br/>奖励</span>
        <b title="图册可用于山河册研习" aria-label={'获得图册 ' + run.completionBooks + ' 册'}>
          <img src="/art/shanhe-codex-book.png" alt=""/>×{run.completionBooks}
        </b>
      </div>}
      <p>{run.playerName}　经过 {run.completedNodeIds.length} 处　战斗 {run.battles} 场</p>
      <small>{view.settlementPending ? '结算尚未保存，可重试' : run.completionBooks > 0 ? '图册已存入山河册' : '征程记录已保存'}</small>
      <div className="spoils-actions">
        <button className="spoils-ok" disabled={busy} onClick={leave}>返回山河图</button>
        {book && <button className="spoils-ok" onClick={book}>查看山河册</button>}
        {view.settlementPending && <button className="spoils-ok" disabled={busy}
          onClick={() => act({ operation: 'settle' })}>重试结算</button>}
      </div>
    </div>
  </section>
}
