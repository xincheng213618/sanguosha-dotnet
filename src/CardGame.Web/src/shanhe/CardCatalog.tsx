import { memo, useLayoutEffect, useRef, useState } from 'react'
import { cardIndex, type PrintedCard } from '../art'
import { CardFace } from '../CardFace'
import { cardPip } from '../game/materials'
import { CardBook } from '../Rules'
import { clean, useJourney } from './api'
import { Inspect } from './Inspect'
import type { Available } from './protocol'
import { printedCard } from '../game/printedCard'
import './CardCatalog.css'

type Face = NonNullable<Available['cards']>[number]
const tabs = ['山河图', '出征牌堆', '征程奖励', '集市', '全库'] as const
const suits = { Heart: '红桃', Spade: '黑桃', Diamond: '方块', Club: '梅花', None: '' }

const FaceButton = memo(function FaceButton({ face, info, study }: {
  face: Face; info?: PrintedCard; study?: string
}) {
  const card = printedCard(face, 0)
  const origins = [
    face.deckCount > 0 && '出征牌堆 ×' + face.deckCount,
    face.reward && '征程奖励', face.shop && '集市',
  ].filter(Boolean).join('　')
  return <Inspect className="sh-printed-face" title={card.displayName + ' ' + cardPip(card)} details={<>
    <b>{card.displayName}　{info?.slot || info?.categoryName}{info?.range ? ' · 攻击范围 ' + info.range : ''}</b>
    <p>{info?.description}</p>
    <p>{suits[face.suit]} {card.rankText}　{origins}</p>
    {study && <p>山河册 · {study}</p>}
    {(face.reward || face.shop) && <p>{info?.slot ? '每战开始时装备，同栏位的新装备会替换原装备。' :
      '作为随身牌获得时，每战开始加入手牌。'}</p>}
  </>}>
    <CardFace card={card}/>
    <span className="sh-face-sources" aria-hidden="true">
      {face.reward && <i>奖</i>}{face.shop && <i className="sh-source-shop">市</i>}
    </span>
    {face.deckCount > 0 && <small>×{face.deckCount}</small>}
  </Inspect>
})

export function CardCatalog() {
  const { available, selection, setup, view } = useJourney()
  const grid = useRef<HTMLDivElement>(null)
  const [scope, switchTo] = useState<typeof tabs[number]>('山河图')
  const [query, search] = useState('')
  const [category, filter] = useState('')
  const edition = setup.editions.find(e => e.id === selection.edition)!
  const cards = available?.cards ?? []
  const term = query.trim().toLowerCase()
  useLayoutEffect(() => { grid.current?.scrollTo(0, 0) }, [scope, category, term])
  const studies = new Map(setup.codex.filter(n => n.cardKind && available?.nodes.includes(n.id))
    .map(n => [n.cardKind, view.profile.unlockedRewardIds.includes(n.key) ? '已研习' : '未研习']))
  const categories = new Set(cards.map(face => cardIndex.get(face.kind)?.categoryName).filter(Boolean))
  const list = cards.filter(face => {
    if (scope === '出征牌堆' && !face.deckCount || scope === '集市' && !face.shop || scope === '征程奖励' && !face.reward) return false
    const info = cardIndex.get(face.kind)
    if (category && category !== info?.categoryName) return false
    if (!term) return true
    const card = printedCard(face, 0)
    const words = [card.displayName, info?.description, info?.slot, suits[face.suit] + card.rankText, cardPip(card), face.kind]
      .join(' ').toLowerCase()
    return term.split(/\s+/).every(part => words.includes(part))
  })
  // Lead with campaign equipment in the overview. The separate deck list keeps its printed order.
  if (scope === '山河图') list.sort((a, b) => Number(!!cardIndex.get(b.kind)?.slot) - Number(!!cardIndex.get(a.kind)?.slot))
  return <section className="sh-card-catalog">
    <nav aria-label="卡牌来源">
      {tabs.map(tab => <button key={tab} aria-pressed={scope === tab} onClick={() => switchTo(tab)}>{tab}</button>)}
    </nav>
    {scope === '全库' ? <CardBook/> : <div className="sh-prints">
      <header>
        <b>{clean(edition.name)}</b>
        <input aria-label="搜索卡牌" type="search" value={query} placeholder="牌名、花色或说明" onChange={e => search(e.target.value)}
          onKeyDown={e => { if (e.key === 'Escape' && query) { e.preventDefault(); search('') } }}/>
        <select aria-label="卡牌类别" value={category} onChange={e => filter(e.target.value)}>
          <option value="">全部类别</option>
          {Array.from(categories, label => <option key={label}>{label}</option>)}
        </select>
      </header>
      <div className="sh-print-grid" ref={grid}>
        {list.map(face => <FaceButton key={face.kind + face.suit + face.rank} face={face}
          info={cardIndex.get(face.kind)} study={studies.get(face.kind)}/>)}
        {!list.length && <p role="status">{!available ? '整理牌目中…' : !available.cards ? '本篇章暂未提供牌目，可查看全库。' :
          '没有匹配的牌面。'}</p>}
      </div>
      <footer>
        <span>× 出征牌堆张数　<i>奖</i> 征程奖励　<i className="sh-source-shop">市</i> 集市</span>
        <span role="status">{new Set(list.map(c => c.kind)).size} 种　{list.length} 个牌面
          {scope === '出征牌堆' && '　共 ' + list.reduce((n, card) => n + card.deckCount, 0) + ' 张'}</span>
      </footer>
    </div>}
  </section>
}
