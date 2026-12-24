import { useEffect, useLayoutEffect, useRef, useState, type CSSProperties } from 'react'
import { Heart, RefreshCw, Search, X } from 'lucide-react'
import { cardIndex } from '../art'
import { rarity, useJourney } from './api'
import type { Available, Expedition, Purchase } from './protocol'
import { CardRow, Choose, Emblem, equipped, RewardInfo, rewardKind, tacticName } from './Rewards'
import { rewardText } from './rewardText'

const categories = ['战法', '装备', '卡牌', '技能', '补给'] as const
type Category = typeof categories[number]
const categoryOf = (item: Purchase, available?: Available): Category => {
  const kind = rewardKind(item.reward, available)
  return kind === '手牌' ? '卡牌' : kind
}
const states: Record<string, string> = {
  Purchased: '已售出', AlreadyOwned: '已拥有', NoSkillSlot: '没有技能栏', RewardLimitReached: '已达上限',
}
const symbols = { '战法': 2, '装备': 3, '卡牌': 4, '技能': 1, '补给': 0 }
const art = '/art/Wushuang/'
const asset = (name: string) => 'url(' + art + name + '.png)'

function Coin() {
  return <i aria-hidden="true" className="stall-coin"/>
}

function Goods({ item, run, hp }: { item: Purchase; run: Expedition; hp: number }) {
  const { available } = useJourney()
  const { reward, goldCost, hpCost, state, canPurchase } = item
  const name = tacticName(item.name).replace(/^技能\s*·\s*/, '').replace(/\s*·\s*\d+钱$/, '')
  const kind = categoryOf(item, available)
  const quality = Math.min(4, Math.max(1, reward?.rarity ?? 1))
  const frame = {
    '--scroll': asset('rogue_award_quality_bg_' + quality),
    '--ribbon': asset('rogue_award_name_bg_' + quality),
    '--medal': asset('rogue_zhanfa_bg_' + quality),
  } as CSSProperties
  const card = reward?.startingEquipment?.[0] ?? reward?.startingCards?.[0]
  const rule = rewardText(item.description || reward?.description || '')
  const short = kind === '战法' && available?.tactics.find(t => t.id === reward?.id)?.description
  const effect = short ? rewardText(short) : rule
  const slot = card && kind === '装备' && equipped(run, card.kind)
  const missing = goldCost - run.gold
  const needsHp = hpCost > 0 && hpCost >= hp
  const shortage = missing > 0 && needsHp ? '差' + missing + '铜币，须留1点体力' :
    missing > 0 ? '还差 ' + missing + ' 铜币' : needsHp ? '支付后需保留 1 点体力' : ''
  const reason = !canPurchase && (states[state] || (!shortage && '不可购买'))
  return <article className={'sh-product stall-item grade-' + quality} style={frame} aria-label={name}>
    <details className="sh-product-rule" name="market-goods">
      <summary title={rule} aria-label={rarity[quality] + kind + ' ' + name + ' 详情'}>
        <span className="stall-kind"><img alt="" src={art + 'rogue_award_type_icon_' + symbols[kind] + '.png'}/>{kind}</span>
        {card ? <><CardRow title="" cards={[card]}/><span className="stall-card-copy">获得卡牌</span></> :
          <>
            <span className="stall-medal"><Emblem item={reward} label={item.name}/></span>
            <strong className="stall-ribbon">{name}</strong>
            <span className="stall-effect">{effect}</span>
          </>}
        <span className="stall-grade">{rarity[quality]}</span>
        {state === 'Purchased' && <img className="stall-stamp" src={art + 'rogue1v1_had_buy.png'} alt="已购得"/>}
      </summary>
      <div className="stall-detail" tabIndex={0} aria-label={name + ' 规则'}>
        <h3>{name}</h3><p>{rule}</p>
        {reward && <RewardInfo reward={reward} summary={rule}/>}
        {hpCost > 0 && <p>支付后需保留 1 点体力。</p>}
        {item.requiresSkillReplacement && <p>需先选择要替换的技能。</p>}
        {canPurchase && goldCost > 0 && <p>支付 {goldCost} 铜币后余 {run.gold - goldCost}，未计返还。</p>}
      </div>
    </details>
    <Choose run={run} className={'sh-purchase' + (state === 'InsufficientResources' ? ' insufficient' : '')}
      command={{ operation: run.hasPersistentMarket ? 'buy' : 'choice', id: item.choiceId }}
      confirm={slot ? '替换装备' : undefined} item={item} reward={reward} disabled={!canPurchase || run.buying}>
      <span className="stall-sr">{name}　{canPurchase ? '购买' : !reason && '资源不足'}</span>
      {reason ? <span>{reason}</span> : <>
        {goldCost > 0 && <><Coin/>{goldCost}<span className="stall-sr">铜币</span></>}
        {hpCost > 0 && <><Heart size="1em"/>{hpCost}<span className="stall-sr">体力</span></>}
        {goldCost === 0 && hpCost === 0 && '免费'}
      </>}
    </Choose>
    {state === 'InsufficientResources' && shortage && <small className="stall-short">{shortage}</small>}
  </article>
}

function Stock({ items, run, hp }: { items: Purchase[]; run: Expedition; hp: number }) {
  const row = useRef<HTMLDivElement>(null)
  const [arrows, setArrows] = useState({ left: false, right: false })
  useLayoutEffect(() => {
    const el = row.current!
    const update = () => {
      const left = el.scrollLeft > 2, right = el.scrollWidth - el.clientWidth - el.scrollLeft > 2
      setArrows(prev => prev.left === left && prev.right === right ? prev : { left, right })
    }
    const wheel = (e: WheelEvent) => {
      if (e.ctrlKey || e.shiftKey || e.deltaX || !e.deltaY || el.scrollWidth <= el.clientWidth ||
        e.target instanceof Element && e.target.closest('.stall-detail')) return
      e.preventDefault()
      el.scrollLeft += e.deltaY * (e.deltaMode === 0 ? 1 : 25)
    }
    const resize = new ResizeObserver(update)
    resize.observe(el)
    el.addEventListener('scroll', update)
    el.addEventListener('wheel', wheel, { passive: false })
    update()
    return () => {
      resize.disconnect()
      el.removeEventListener('scroll', update)
      el.removeEventListener('wheel', wheel)
    }
  }, [items.length])
  function turn(direction: number) {
    const group = row.current!
    const [first, second] = group.children
    if (!first || !second) return
    const step = second.getBoundingClientRect().left - first.getBoundingClientRect().left
    if (step > 0) group.scrollBy({ left: direction * step * Math.max(1, Math.floor(group.clientWidth / step)) })
  }
  return <div className="stall-shelf">
    <button className="stall-turn prev" aria-label="上一批商品" disabled={!arrows.left} onClick={() => turn(-1)}/>
    <div className="stall-row" ref={row}>
      {items.map(i => <Goods item={i} key={i.choiceId} run={run} hp={hp}/>)}
      {!items.length && <p className="stall-empty" role="status">没有匹配的商品</p>}
    </div>
    <button className="stall-turn next" aria-label="下一批商品" disabled={!arrows.right} onClick={() => turn(1)}/>
  </div>
}

export function Market({ run }: { run: Expedition }) {
  const { busy, act, view, available } = useJourney()
  const me = view.battle?.game?.players.find(p => p.seat === view.battle?.viewerSeat)
  const hp = me?.hp ?? run.hp
  const [category, setCategory] = useState<Category>('战法')
  const [query, setQuery] = useState<string | null>(null)
  const bazaar = useRef<HTMLDivElement>(null)
  const searching = query !== null
  useEffect(() => {
    const root = bazaar.current!
    const dialog = root.closest('dialog')
    const host: HTMLElement = dialog ?? root
    const cancel = (event: KeyboardEvent) => {
      // The last Escape belongs to the dialog itself. A shop on the old route
      // still requires the explicit leave action, which advances the expedition.
      if (event.key !== 'Escape' || event.isComposing || event.defaultPrevented ||
          !(event.target instanceof Element) || event.target.closest('dialog') !== dialog) return
      const open = root.querySelector<HTMLDetailsElement>('.sh-product-rule[open]')
      if (!open && !searching && !event.repeat) return
      event.preventDefault()
      event.stopPropagation()
      if (event.repeat) return
      if (open) {
        open.open = false
        open.querySelector('summary')?.focus()
      } else {
        setQuery(null)
        root.querySelector<HTMLButtonElement>('.stall-search')?.focus()
      }
    }
    host.addEventListener('keydown', cancel)
    return () => host.removeEventListener('keydown', cancel)
  }, [searching])
  const term = query?.trim().toLowerCase()
  const tabs = categories.filter(t => run.shopItems.some(item => categoryOf(item, available) === t))
  const selected = tabs.includes(category) ? category : tabs[0] ?? '战法'
  const list = run.shopItems.filter(item => term ?
    (item.name + rewardText(item.description)).toLowerCase().includes(term) : categoryOf(item, available) === selected)
  const free = run.shopFreeRefreshRemaining
  const refreshing = free > 0 || run.shopPaidRefreshRemaining > 0 || run.shopPaidRefreshUnlimited
  const gear = [['Weapon', '武器'], ['Armor', '防具'], ['Treasure', '宝物']].map(([key, slot]) => {
    const names = me ? me.equipment.filter(card => card.occupiedEquipmentSlot ?
      card.occupiedEquipmentSlot === key : cardIndex.get(card.kind)?.slot === slot).map(card => card.displayName)
      : run.startingEquipment.map(card => cardIndex.get(card.kind)).filter(item => item?.slot === slot).map(item => item?.displayName)
    return slot + ' ' + (names.join('、') || '无')
  })
  const heading = {
    '战法': '已获得战法 ' + run.tactics.length + ' 项',
    '装备': gear.join('　'),
    '卡牌': '随身卡牌 ' + run.startingCards.length + ' 张',
    '技能': '额外技能 ' + run.extraSkills.length + ' / ' + run.extraSkillSlots,
    '补给': '体力 ' + hp + ' / ' + (me?.maxHp ?? run.maxHp),
  }
  const note = {
    '战法': '',
    '装备': '每场战斗开始时装备，同一栏位的新装备替换旧装备',
    '卡牌': '每场战斗开始时获得随身卡牌',
    '技能': '额外技能栏已满时，可选择替换技能',
    '补给': '',
  }
  return <div className="sh-bazaar" ref={bazaar}>
    <aside>
      <div className="stall-title" aria-label="集市"><span>集</span><span>市</span></div>
      <nav aria-label="商品分类">{tabs.map(t => <button key={t} aria-pressed={!term && selected === t}
        onClick={() => { setQuery(null); setCategory(t) }}>{t}</button>)}</nav>
      <button className="stall-refresh" disabled={busy || run.buying || !refreshing || run.shopRefreshCost > run.gold}
        onClick={() => act({ operation: 'refresh' })}>
        <span><RefreshCw size="1.15em"/>{free > 0 ? '免费刷新 ' + free + ' 次' : run.shopPaidRefreshUnlimited ? '刷新商品' :
          '剩余刷新次数 ' + run.shopPaidRefreshRemaining}</span>
        {refreshing && !free && <span>刷新消耗 <Coin/>{run.shopRefreshCost}</span>}
      </button>
      {!run.hasPersistentMarket && <button className="stall-leave" disabled={busy}
        onClick={() => act({ operation: 'choice', id: '$leave' })}>离开集市</button>}
    </aside>
    <div className="stall-main">
      <header className="stall-controls">
        {query == null ? <span className="stall-current">{heading[selected]}</span> :
          <input type="search" aria-label="搜索商品" placeholder="搜索全部商品" autoFocus value={query}
            onChange={e => setQuery(e.target.value)}/>}
        <button className="stall-search" aria-label={query == null ? '搜索商品' : '关闭搜索'}
          onClick={() => setQuery(query == null ? '' : null)}>{query == null ? <Search/> : <X/>}</button>
        <span className="stall-vital"><Heart size="1em"/>{hp}/{me?.maxHp ?? run.maxHp}</span>
        <span className="stall-purse"><Coin/>{run.gold}<span className="stall-sr">铜币</span></span>
      </header>
      <Stock key={term ? 'search-' + term : selected} items={list} run={run} hp={hp}/>
      <footer>
        {view.battle ? '战中购买立即生效，胜利后保留，撤退或战败时还原。' :
          !term && note[selected] && note[selected] + '。'}
        {run.shopRestockOnPurchase && '购买后自动补货。'}
      </footer>
    </div>
  </div>
}
