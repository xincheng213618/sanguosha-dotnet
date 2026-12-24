import { useEffect, useState, type ReactNode } from 'react'
import { BookMarked, Check, Coins, Heart, RefreshCw, Search, Shield, Swords } from 'lucide-react'
import { cardIndex, portrait } from '../art'
import { CardFace } from '../CardFace'
import { Modal } from '../Controls'
import { clean, rankRules, ranks, rarity, useJourney } from './api'
import type { ShanheTactic } from '../game/protocol'
import type { Available, Category, Command, Expedition, Purchase, Reward, Setup, StartingCard } from './protocol'

const categories: Record<Category, string> = { Skill: '技能', Tactic: '战法', Supply: '补给', Card: '卡牌' }
const categoryRules: Record<Category, string> = {
  Skill: '研习额外武将技能', Tactic: '获得本次征程的战法', Supply: '整备队伍，补充资源', Card: '获得初始手牌或装备',
}
const purchaseStates: Record<string, string> = {
  Purchased: '已售出', AlreadyOwned: '已拥有', InsufficientResources: '资源不足',
  NoSkillSlot: '没有技能栏', RewardLimitReached: '已达上限',
}
const rewardKind = (item: Reward | null) => item?.skillId ? '技能' : item?.startingEquipment?.length ? '装备' :
  item?.startingCards?.length ? '手牌' : item?.heal || item?.gold || item?.addSkillSlots ? '补给' : '战法'

export function Mark({ name, icon, kind, face }: { name: string; icon?: number | null; kind?: string | null; face?: string }) {
  if (face) return <img className="sh-icon sh-face" src={face} alt=""/>
  if (icon) return <img className="sh-icon" src={'/art/Shanhe/' + icon + '.png'} alt=""/>
  if (kind) return <span className="sh-icon sh-card" aria-hidden="true"><CardFace kind={kind}/></span>
  return <span className="sh-icon sh-char">{clean(name).replace(/^.*·/, '')[0]}</span>
}
const tacticName = (name: string) => name.replace(/^(战法|传习)\s*·\s*/, '')
const iconId = (setup: Setup, id: string) => setup.icons[id] ?? setup.codex.find(item => item.runtimeId === id)?.icon

export function tacticsFor(run: Expedition, setup: Setup, available?: Available): ShanheTactic[] {
  const rules = new Map(available?.tactics.map(t => [t.id, t]))
  return run.tactics.map(t => {
    const rule = rules.get(t.id)
    const icon = iconId(setup, t.id)
    return {
      id: t.id, name: tacticName(t.name), description: rule?.description || t.description,
      skillId: t.tacticSkillId || t.campaignEconomy?.battleSkillId || undefined,
      rarity: rule?.rarity || t.rarity || 1, icon: icon ? '/art/Shanhe/' + icon + '.png' : undefined,
    }
  })
}

export function TacticAtlas({ run }: { run?: Expedition }) {
  const { setup, available, selection } = useJourney()
  const [query, search] = useState('')
  const [grade, filter] = useState(0)
  const [page, turn] = useState(0)
  const [ownedOnly, owned] = useState(false)
  const ownedIds = new Set(run?.tactics.map(t => t.id))
  const edition = setup.editions.find(e => e.id === selection.edition)!
  const term = query.trim().toLowerCase()
  const matches = available?.tactics.filter(t => (!grade || t.rarity === grade) &&
    (!ownedOnly || ownedIds.has(t.id)) && (!term || (t.name + t.description).toLowerCase().includes(term))) ?? []
  const pages = Math.max(1, Math.ceil(matches.length / 12))
  const index = Math.min(page, pages - 1)
  useEffect(() => { turn(0) }, [grade, query, ownedOnly, available])
  if (!available) return <p role="status">正在整理战法…</p>
  return <div className="sh-market sh-handbook">
    <header className="bar">
      <b>{clean(edition.name)}　·　{matches.length} 项</b>
      <label className="sh-find"><Search size={16}/><input type="search" aria-label="搜索战法" placeholder="搜索名称或效果"
        value={query} onChange={event => search(event.target.value)}/></label>
    </header>
    <div className="sh-market-controls">
      <div className="sh-tabs">{['全部', ...rarity.slice(1)].map((title, i) =>
        <button key={i} aria-pressed={grade === i} onClick={() => filter(i)}>{title}</button>)}
        {run && <button aria-pressed={ownedOnly} onClick={() => owned(!ownedOnly)}>本次已获得</button>}
      </div>
      <div className="tools">
        <button className="sh-link" disabled={index === 0} onClick={() => turn(index - 1)}>上一页</button>
        <small>{index + 1} / {pages}</small>
        <button className="sh-link" disabled={index + 1 >= pages} onClick={() => turn(index + 1)}>下一页</button>
      </div>
    </div>
    <div className="sh-products">{matches.slice(index * 12, index * 12 + 12).map(t =>
      <article key={t.id} className={'sh-product grade-' + (t.rarity || 1)}>
        <Mark name={t.name} icon={iconId(setup, t.id)}/>
        <div><small>{rarity[t.rarity || 1]}{ownedIds.has(t.id) && ' · 已获得'}</small>
          <h4>{tacticName(t.name)}</h4></div><p>{t.description}</p>
      </article>)}</div>
    {!matches.length && <p className="sh-notes">没有符合条件的战法。</p>}
  </div>
}

function Emblem({ item, face, label }: { item: Reward | null; face?: string; label?: string }) {
  const { setup } = useJourney()
  return <Mark name={item?.name ?? label ?? '策'} icon={item ? iconId(setup, item.id) : undefined}
    kind={item?.startingCards?.[0]?.kind || item?.startingEquipment?.[0]?.kind} face={face}/>
}

function Cost({ gold, hp }: { gold: number; hp: number }) {
  return <span className="sh-cost">{gold > 0 && <><Coins size={15}/>{gold}</>}{hp > 0 && <><Heart size={14}/>{hp}</>}</span>
}

function equipped(run: Expedition, kind: string) {
  const slot = cardIndex.get(kind)?.slot
  return slot ? run.startingEquipment.map(c => cardIndex.get(c.kind)).find(card => card?.slot === slot) : undefined
}

function RewardInfo({ reward, summary = reward.description }: { reward: Reward; summary?: string }) {
  const { available, view: { run } } = useJourney()
  const cards = [...(reward.startingCards ?? []), ...(reward.startingEquipment ?? [])]
  const rule = available?.tactics.find(t => t.id === reward.id)?.description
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

function Choose({ run, command, reward, item, disabled, children, className, confirm }: {
  run: Expedition; command: Command; reward: Reward | null; item?: Purchase
  disabled?: boolean; className: string; children: ReactNode; confirm?: string
}) {
  const { act, busy } = useJourney()
  const [replace, open] = useState(false)
  const [pending, select] = useState(false)
  const full = run.extraSkills.length >= run.extraSkillSlots
  const requires = item ? item.requiresSkillReplacement : !!reward?.skillId && full && command.operation !== 'opening'
  const skills = run.extraSkills.filter(s => !item || item.replaceableSkillIds.includes(s.id))
  const commit = async () => {
    if (requires) { select(false); open(true) }
    else if (await act(command)) select(false)
  }
  return <>
    <button className={className + ' grade-' + (reward?.rarity || 1)}
      disabled={busy || disabled || (requires && !skills.length)} onClick={() => confirm ? select(true) : commit()}>
      {children}
      {requires && <small>{skills.length ? '需替换技能' : '没有可替换技能'}</small>}
    </button>
    {pending && confirm && <Modal title={confirm} close={() => select(false)}>
      <div className="sh-choice-preview">
        {item && <div className="bar"><strong>{item.name}</strong><Cost gold={item.goldCost} hp={item.hpCost}/></div>}
        {reward && <>
          {!reward.startingEquipment?.length && !reward.startingCards?.length && <Emblem item={reward}/>}
          <p>{reward.description}</p>
          <RewardInfo reward={reward}/>
        </>}
        {run.currentKind === 'Camp' && <small>当前体力上限 {run.maxHp}　摸牌加成 +{run.bonuses.draw}</small>}
      </div>
      <div className="sh-actions"><button className="secondary" onClick={() => select(false)}>重新选择</button>
        <button className="primary" disabled={busy} onClick={commit}>
          {item ? '确认购买' : command.operation === 'skip' ? '确认折换' : command.operation === 'choice' ? '确认休整' : '确认领取'}
        </button></div>
    </Modal>}
    {replace && <Modal title="选择替换技能" close={() => open(false)}>
      <p>技能栏已满，选择一项技能替换为「{reward?.name}」。</p>
      <div className="sh-options">{skills.map(s => <button key={s.id} className="sh-option" disabled={busy}
        onClick={async () => { if (await act({ ...command, replace: s.id })) open(false) }}>
        <b>{s.name}</b><p>{s.description}</p></button>)}</div>
    </Modal>}
  </>
}

function Offers({ run, offers, group }: { run: Expedition; offers: Reward[]; group?: string }) {
  const action = group ? 'boss' : run.phase === 'OpeningSkillDraft' ? 'opening' : 'reward'
  return <div className="sh-offers">{offers.map(r => <Choose key={r.id} className="sh-offer"
    run={run} command={{ operation: action, id: r.id, group }} reward={r} confirm={tacticName(r.name)}>
    <Emblem item={r}/><small>{rarity[r.rarity || 1]} · {rewardKind(r)}</small>
    <h3>{tacticName(r.name)}</h3><p>{r.description}</p><strong>选择</strong>
  </Choose>)}</div>
}

function BossRewards({ run }: { run: Expedition }) {
  const { busy, act } = useJourney()
  const boss = run.bossRewardSummary!
  const [id, select] = useState<string>()
  const current = boss.groups.find(group => group.id === id && !group.isResolved)
  const remaining = boss.groups.filter(g => !g.isResolved).length
  return <section className="sh-scroll sh-prizes">
    <div className="sh-kicker">{remaining ? '还有 ' + remaining + ' 组待领取' : '奖励已领取'}</div>
    <h2>{boss.title}</h2>
    <p>{boss.fixedGold > 0 && '铜币 +' + boss.fixedGold}　{boss.skillSlots > 0 && '额外技能栏 +' + boss.skillSlots}</p>
    {current ? <>
      <p>{current.name}　·　{current.offers.length} 选一{current.canSkip ? '，可折换铜币' : '，必须领取'}</p>
      <Offers run={run} offers={current.offers} group={current.id}/>
      <div className="sh-actions">
        <button className="secondary" disabled={busy} onClick={() => select(undefined)}>返回奖励总览</button>
        {current.canSkip && <Choose className="secondary" run={run} reward={null}
          command={{ operation: 'skip', group: current.id }} confirm={'放弃本组并换取 ' + current.skipGold + ' 铜币？'}>
          放弃本组 · 获得 {current.skipGold} 铜币</Choose>}
      </div>
    </> : <div className="sh-offers">{boss.groups.map(g => {
      const preview = g.selectedReward ? [g.selectedReward] : g.isResolved ? [] : g.offers.slice(0, 3)
      const grade = Math.max(1, ...preview.map(item => item.rarity || 1))
      return <button key={g.id} className={'sh-offer sh-group grade-' + grade} onClick={() => select(g.id)} disabled={g.isResolved}>
        <div className="row">{preview.map(item => <Emblem key={item.id} item={item}/>)}</div>
        <h3>{g.name}</h3><p>{g.isSkipped ? '已折换铜币 +' + g.skipGold : preview.map(item => tacticName(item.name)).join('、') || '奖励已取尽'}</p>
        <strong>{g.isResolved ? <><Check size={15}/> 已处理</> : '选择一项'}</strong>
      </button>
    })}</div>}
    {boss.canConfirm && <button className="primary" disabled={busy} onClick={() => act({ operation: 'confirm' })}>确认结算</button>}
  </section>
}

export function Decision({ run }: { run: Expedition }) {
  const { act, busy, profile } = useJourney()
  if (run.bossRewardSummary) return <BossRewards run={run}/>
  if (run.phase === 'NodeChoice') {
    if (run.currentKind === 'Shop' && !run.hasPersistentMarket)
      return <section className="sh-scroll sh-local-market"><Market run={run}/></section>
    return <section className="sh-scroll sh-incident">
      <div className="sh-kicker">{run.currentKind === 'Camp' ? '行军休整' : '行旅奇遇'}</div>
      <h2>{run.currentStoryEventName || clean(run.currentName || '途中')}</h2>
      <p>{run.storyText}</p>
      <div className="sh-options">
        {run.nodeChoices.map(n => <Choose run={run} key={n.id} command={{ operation: 'choice', id: n.id }}
          confirm={run.currentKind === 'Camp' ? n.name : undefined}
          disabled={n.goldCost > run.gold || n.hpCost >= run.hp && n.hpCost > 0}
          reward={n.reward} className="sh-option">
          {(n.reward || n.companion) && <Emblem item={n.reward} face={n.companion ? portrait(n.companion, profile.prefs.skins) : undefined}/>}
          <div><b>{n.battleNodeId && <Swords size={17}/>}{n.name}</b>
            <p>{n.description || n.reward?.description}</p></div>
          <Cost gold={n.goldCost} hp={n.hpCost}/>
        </Choose>)}
        {!run.nodeChoices.length && <button className="primary" disabled={busy}
          onClick={() => act({ operation: 'choice', id: '$leave' })}>继续前行</button>}
      </div>
    </section>
  }
  const opening = run.phase === 'OpeningSkillDraft'
  return <section className="sh-scroll sh-prizes">
    <div className="sh-kicker">{opening ? '启程' : '胜利 · ' + clean(run.currentName || '')}</div>
    <h2>{opening ? '选择初始技能' : run.rewardCategories.length ? '选择奖励类别' : '择取战利品'}</h2>
    {run.rewardCategories.length ? <>
      <p>选择一个类别后，再从该类奖励中领取一项。</p>
      <div className="sh-offers">{run.rewardCategories.map(category =>
        <button key={category} className="sh-offer grade-3" disabled={busy}
          onClick={() => act({ operation: 'category', id: category })}>
          <Mark name={categories[category]}/><h3>{categories[category]}</h3><p>{categoryRules[category]}</p>
        </button>)}</div>
    </> : <Offers run={run} offers={opening ? run.openingSkillOffers : run.rewardOffers}/>}
    {run.canSkipReward && <Choose className="secondary" run={run} reward={null} command={{ operation: 'skip' }}
      confirm={'放弃奖励并换取 ' + run.rewardSkipGold + ' 铜币？'}>放弃奖励 · 获得 {run.rewardSkipGold} 铜币</Choose>}
  </section>
}

export function Market({ run }: { run: Expedition }) {
  const { busy, act, view } = useJourney()
  const me = view.battle?.game?.players.find(p => p.seat === view.battle?.viewerSeat)
  const hp = me?.hp ?? run.hp
  const [category, setCategory] = useState('全部')
  const [word, setWord] = useState('')
  const local = !run.hasPersistentMarket
  const stock = run.shopItems
  const tabs = ['全部', ...new Set(stock.map(i => rewardKind(i.reward)))]
  const selected = tabs.includes(category) ? category : '全部'
  const shown = stock.filter(i => (selected === '全部' || selected === rewardKind(i.reward)) &&
    (!word.trim() || (i.name + i.description).includes(word.trim())))
  const free = run.shopFreeRefreshRemaining
  const refreshing = free > 0 || run.shopPaidRefreshRemaining > 0 || run.shopPaidRefreshUnlimited
  return <div className="sh-market">
    <header className="bar">
      <div className="row"><b><Coins size={17}/>{run.gold} 铜币</b>
        <b><Heart size={16}/>{hp} / {me?.maxHp ?? run.maxHp}</b>
        <small>{free ? '剩余免费刷新 ' + free + ' 次' : run.shopPaidRefreshUnlimited ? '可反复刷新' :
          '剩余刷新 ' + run.shopPaidRefreshRemaining + ' 次'}</small>
      </div>
      <div className="tools">
        <button className="secondary" disabled={busy || run.buying || !refreshing || run.shopRefreshCost > run.gold}
          onClick={() => act({ operation: 'refresh' })}>
          <RefreshCw size={15}/>刷新{refreshing && (free ? ' · 免费' : ' · ' + run.shopRefreshCost + ' 铜币')}
        </button>
        {local && <button className="primary" disabled={busy}
          onClick={() => act({ operation: 'choice', id: '$leave' })}>离开集市</button>}
      </div>
    </header>
    <div className="sh-market-controls">
      <div className="sh-tabs">{tabs.map(t => <button key={t}
        aria-pressed={selected === t} onClick={() => setCategory(t)}>{t}</button>)}</div>
      <label className="sh-find"><Search size={16}/><input type="search" aria-label="搜索商品" placeholder="搜索商品"
        value={word} onChange={e => setWord(e.target.value)}/></label>
    </div>
    {view.battle && <small>战斗中购买即时生效。胜利后保存本场变更，撤退或战败会还原。</small>}
    {run.shopRestockOnPurchase && <small>　购买后自动补货。</small>}
    <div className="sh-products">{shown.map(i => {
      const shortage = [i.goldCost > run.gold && '还差 ' + (i.goldCost - run.gold) + ' 铜币',
        i.hpCost > 0 && i.hpCost >= hp && '支付后需保留 1 点体力'].filter(Boolean).join('，')
      const summary = i.description || i.reward?.description || i.name
      return <article className={'sh-product grade-' + (i.reward?.rarity || 1)} key={i.choiceId}>
        <Emblem item={i.reward} label={i.name}/>
        <div><small>{rarity[i.reward?.rarity || 1]} · {rewardKind(i.reward)}</small>
          <h4>{tacticName(i.name)}</h4></div>
        <details className="sh-product-rule">
          <summary>{summary}<small>查看详情</small></summary>
          {i.reward && <RewardInfo reward={i.reward} summary={summary}/>}
          {i.hpCost > 0 && <p>支付后需保留 1 点体力。</p>}
          {i.requiresSkillReplacement && <p>需先选择要替换的技能。</p>}
          {i.canPurchase && i.goldCost > 0 && <p>支付 {i.goldCost} 铜币后余 {run.gold - i.goldCost}，未计返还。</p>}
          {!i.canPurchase && rewardKind(i.reward) === '战法' && <p>当前已有 {run.tactics.length} 项战法。</p>}
        </details>
        {i.state === 'InsufficientResources' && shortage && <small>{shortage}</small>}
        <Choose run={run} className="sh-purchase" command={{ operation: local ? 'choice' : 'buy', id: i.choiceId }}
          confirm={i.reward?.startingEquipment?.some(c => equipped(run, c.kind)) ? '替换装备' : undefined}
          item={i} reward={i.reward} disabled={!i.canPurchase || run.buying}>
          <b>{purchaseStates[i.state] || '购买'}</b><Cost gold={i.goldCost} hp={i.hpCost}/>
        </Choose>
      </article>
    })}</div>
    {!shown.length && <p className="sh-notes">没有匹配的商品。</p>}
  </div>
}

const ranksText = ['', 'A', '2', '3', '4', '5', '6', '7', '8', '9', '10', 'J', 'Q', 'K']
function CardRow({ title, cards }: { title: string; cards: StartingCard[] }) {
  if (!cards.length) return null
  return <>{title && <h3>{title}</h3>}
    <div className="sh-card-row">{cards.map((card, index) => <div key={index} title={cardIndex.get(card.kind)?.description}>
      <CardFace card={{ ...card, id: index, rankText: ranksText[card.rank] ?? '',
        displayName: cardIndex.get(card.kind)?.displayName ?? card.kind }}/>
    </div>)}</div>
  </>
}

export function Inventory({ run }: { run: Expedition }) {
  const { setup, profile, view, available } = useJourney()
  const [tab, show] = useState<'party' | 'schools' | 'atlas'>('party')
  const schools = tab === 'schools'
  const hero = setup.generals.find(g => g.id === run.playerGeneralId)
  const rank = run.playerRank - 1
  const player = view.battle?.game?.players.find(p => p.seat === view.battle?.viewerSeat)
  return <div className="sh-pack-body">
    <div className="sh-tabs">
      <button aria-pressed={tab === 'party'} onClick={() => show('party')}><Shield size={16}/>当前队伍</button>
      <button aria-pressed={schools} onClick={() => show('schools')}><BookMarked size={16}/>战法流派</button>
      <button aria-pressed={tab === 'atlas'} onClick={() => show('atlas')}>战法图鉴</button>
    </div>
    {schools && view.battle && <p>当前显示本场出征时的流派进度。胜利后会计入战中购买的战法。</p>}
    {tab === 'atlas' ? <TacticAtlas run={run}/> : schools ? <div className="sh-schools">{run.schools.map(row => <section key={row.school.id}>
      <div className="bar"><b>{row.school.name}</b><small>{row.isComplete ? '已集齐' : '收集中'}</small></div>
      <div className="row">{row.school.requirements.map((quantity, i) => quantity > 0 &&
        <em key={i} className={'grade-' + (i + 1)}>{rarity[i + 1]} {row.ownedCounts[i]} / {quantity}</em>)}</div>
      <p>{row.school.description}</p>
    </section>)}{!run.schools.length && <p>本篇章没有战法流派。</p>}</div> : <>
      <div className="sh-inventory-hero">
        <img alt="" src={portrait(run.playerGeneralId, profile.prefs.skins, hero?.portraitKey)}/>
        <div><h3>{run.playerName} · {ranks[rank]}　{player?.hp ?? run.hp}/{player?.maxHp ?? run.maxHp}</h3>
          <p>{rankRules[rank]}{rank === 4 && (run.rebirthUsed ? ' 已使用重生。' : ' 重生尚未使用。')}</p>
          <small>起手 +{run.bonuses.initialHand}　摸牌 +{run.bonuses.draw}　出杀 +{run.bonuses.slash}</small>
        </div>
      </div>
      {!!run.companions.length && <><h3>同行伙伴</h3><div className="sh-party">
        {run.companions.map((companion,i) => <details key={i}>
          <summary><img alt="" src={portrait(companion.id, profile.prefs.skins, companion.portraitKey)}/>
            <b>{companion.name}</b>　基础体力 {companion.baseHp}</summary>
          {companion.skills.map(skill => <p key={skill.id ?? skill.name}><b>{skill.name}</b>　{skill.description}</p>)}
        </details>)}
      </div></>}
      <h3>武将技能　·　额外技能 {run.extraSkills.length}/{run.extraSkillSlots}</h3>
      {[...(hero?.skills ?? []), ...run.extraSkills].map(s => <p key={s.id ?? s.name}><b>{s.name}</b>　{s.description}</p>)}
      <h3>战法　·　{run.tactics.length}</h3>
      {tacticsFor(run, setup, available).map((item,index) => <div key={index} className="sh-tactic">
        <Mark name={item.name} icon={iconId(setup, item.id)}/>
        <p><b>{item.name}</b>　{item.description}</p>
      </div>)}
      <CardRow title="初始手牌" cards={run.startingCards}/>
      <CardRow title="初始装备" cards={run.startingEquipment}/>
    </>}
  </div>
}
