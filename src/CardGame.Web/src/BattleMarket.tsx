import { useEffect, useState, type CSSProperties, type ReactNode } from 'react'
import { Timer } from 'lucide-react'
import { cardIndex } from './art'
import { CardFace } from './CardFace'
import { Modal } from './Controls'
import { printedCard } from './game/printedCard'
import type { GameSnapshot, LanAction, RoomView, WushuangShopOffer, WushuangSnapshot } from './game/protocol'
import type { Decision } from './game/useDecision'
import './WushuangMarket.css'

/** Interpolate the last server reading. Only the server can expire a turn. */
export function Countdown({ milliseconds, running, label, duration, prompt }: {
  milliseconds: number; running: boolean; label: string; duration?: number; prompt?: string
}) {
  const [remaining, show] = useState(milliseconds)
  useEffect(() => {
    const started = performance.now()
    const update = () => show(Math.max(0, milliseconds - (running ? performance.now() - started : 0)))
    update()
    if (running) {
      const timer = window.setInterval(update, 250)
      return () => clearInterval(timer)
    }
  }, [milliseconds, running])
  const seconds = Math.ceil(remaining / 1000)
  const time = Math.floor(seconds / 60) + ':' + String(seconds % 60).padStart(2, '0')
  return <span className={'combat-clock' + (seconds <= 5 ? ' urgent' : '')} aria-label={label}>
    {duration ? <><span className="ws-time-track" aria-hidden="true">
      <i style={{ transform: 'scaleX(' + Math.min(1,remaining / duration) + ')' }}/>
    </span><b>{prompt}</b></> : <Timer size={16}/>}
    <span>{time}</span>
  </span>
}

const types = { Skill:'技能', Draw:'摸牌', Recover:'回复', MaxHp:'体力上限', Tactic:'战法', Card:'卡牌' }
const icons = { Skill:3, Draw:0, Recover:0, MaxHp:0, Tactic:2, Card:4 }
const art = '/art/Wushuang/'
const qualityIndex = (quality: number) => Math.max(1,Math.min(4,quality || 1))

export function TacticIcon({id,quality}: {id: number; quality: number}) {
  return <img className="duel-tactic" alt="" src={'/art/Shanhe/' + id + '.png'}
    style={{backgroundImage:'url(' + art + 'rogue_zhanfa_bg_' + qualityIndex(quality) + '.png)'}}/>
}

function Token() {
  return <img src={art + 'roguelike1v1_hufu_icon.png'} className="ws-token" alt=""/>
}

// Preserve the original shelf position after a sale. Only action IDs issued
// for this seat, window and offer may be submitted, never the displayed slot.
const position = (offer: WushuangShopOffer) => Number(/:(\d+):offer$/.exec(offer.id)?.[1] ?? Infinity)

function Product({ offer, full }: { offer: WushuangShopOffer; full: boolean }) {
  const { name, description, kind, cardKind, cardSuit, cardRank, tacticId, quality } = offer
  const info = cardKind ? cardIndex.get(cardKind) : undefined
  const equipment = info?.slot
  const type = equipment ? '装备' : types[kind]
  const card = cardKind && cardSuit && cardRank
    ? printedCard({ kind: cardKind, suit: cardSuit, rank: cardRank },offer.cardOfferId ?? 0)
    : undefined
  const grade = qualityIndex(quality)
  const frame = {
    '--ws-frame':'url(' + art + 'rogue_award_quality_bg_' + grade + '.png)',
    '--ws-ribbon':'url(' + art + 'rogue_award_name_bg_' + grade + '.png)',
  } as CSSProperties
  return <details className="ws-face" name="ws-merchandise" style={frame} onKeyDown={e => {
    if (e.key === 'Escape' && e.currentTarget.open) {
      e.preventDefault()
      e.currentTarget.open = false
      e.currentTarget.querySelector('summary')?.focus()
    }
  }}>
    <summary aria-label={'查看' + type + ' ' + name}>
      <span className="ws-kind"><img src={art + 'rogue_award_type_icon_' + icons[kind] + '.png'} alt=""/>
        {type}</span>
      {cardKind ? <>
        <CardFace card={card} kind={cardKind} label={name}/>
        <span className="ws-receive">{equipment ? <>立即装备<br/>离开装备区后销毁</> : '获得卡牌'}</span>
      </> : tacticId != null ? <>
        <TacticIcon id={tacticId} quality={quality}/>
        <span className="ws-ribbon">{name}</span>
        <span className="ws-effect">{description}</span>
      </> : <>
        <span className="ws-skill-name">{name}</span>
        <span className="ws-effect ws-skill-effect">{description}</span>
        {full && <img className="ws-full" src={art + 'rg1v1_full_replace.png'} alt="已满替换"/>}
      </>}
    </summary>
    <div className="ws-reading" tabIndex={0}>
      <b>{name}</b>
      {info && !equipment && <p>{info.description}</p>}
      <p>{description}</p>
      {full && <p>技能槽已满，购买时需替换一项技能。</p>}
    </div>
  </details>
}

function ReplaceSkill({ offer, actions, skill, disabled, submit, close }: {
  offer: WushuangShopOffer; actions: LanAction[]; skill: (id:string) => {name:string; description:string}
  disabled: boolean; submit: (id:string) => void; close: () => void
}) {
  const [chosen, select] = useState<string>()
  const selected = actions.find(a => a.replaceSkillId === chosen)
  const old = chosen && skill(chosen)
  return <Modal title="选择替换技能" size="ws-replace" close={close}>
    <h3>{offer.name}</h3>
    <p>{offer.description}</p>
    <div className="ws-existing">{actions.map(a => {
      const id = a.replaceSkillId!
      const item = skill(id)
      return <button key={id} disabled={disabled} aria-pressed={chosen === id}
        title={item.description} onClick={() => select(id)}>{item.name}</button>
    })}</div>
    <div className="ws-old-skill">
      {old ? <><b>【{old.name}】</b>{old.description}</> : '请选择要替换的技能。'}
    </div>
    <p>{old && '【' + old.name + '】 → 【' + offer.name + '】　'}{offer.cost ? '消耗 ' + offer.cost + ' 虎符' : '免费'}</p>
    <footer>
      <button disabled={disabled || !selected} onClick={() => {
        if (!selected) return
        submit(selected.id)
        close()
      }}>确认替换</button>
      <button onClick={close}>取消</button>
    </footer>
  </Modal>
}

function Offer({offer, shop, d, skill, preview}: {
  offer: WushuangShopOffer; shop: WushuangSnapshot; d: Decision
  skill: (id:string) => {name:string; description:string}; preview: boolean
}) {
  const [replacing, replace] = useState(false)
  const actions = d.shopActions.filter(a => a.kind === 'BuyWushuangOffer' && a.offerId === offer.id)
  const replacements = actions.filter(a => a.replaceSkillId)
  const direct = actions.find(a => !a.replaceSkillId)
  const purchased = shop.purchasedOffers.some(o => o.id === offer.id)
  const opening = shop.phase === 'OpeningTactic'
  const full = !!offer.skillId && shop.extraSkillIds.length >= shop.extraSkillCapacity
  const short = offer.cost > shop.tokens
  const disabled = d.disabled || !actions.length || short || (full && !replacements.length)
  const price = offer.cost ? offer.cost + ' 虎符' : '免费'
  const label = opening ? '选取战法 ' + offer.name :
    (full ? '替换技能 ' : '购买 ') + offer.name + ' · ' + price + (short ? ' · 虎符不足' : '')
  const caption = opening ? '选择' : offer.cost ? <><Token/>{offer.cost}</> : '免费'
  return <article className="market-offer" aria-label={offer.name} data-sold={purchased || undefined}>
    <Product offer={offer} full={full && !purchased}/>
    <div className="ws-cost" data-free={!offer.cost && !opening || undefined} data-short={short || undefined}>
      {purchased ? <img className="ws-sold" src={art + 'rogue1v1_had_buy.png'} alt="已购买"/> :
        preview ? <span aria-label={price}>{caption}</span> :
        <button aria-label={label} title={label} disabled={disabled} onClick={() => {
          if (direct && !full) d.submitAction(direct.id)
          else replace(true)
        }}>{caption}</button>}
    </div>
    {!preview && !purchased && !!replacements.length && <>
      {direct && !full && <button className="ws-optional" disabled={disabled}
        aria-label={'改为替换技能 ' + offer.name} onClick={() => replace(true)}>替换</button>}
      {replacing && <ReplaceSkill offer={offer} actions={replacements} skill={skill}
        disabled={disabled} submit={d.submitAction} close={() => replace(false)}/>}
    </>}
  </article>
}

export function BattleMarket({game, view, d, shop, closePreview, hide, clock}: {
  game: GameSnapshot; view: RoomView; d: Decision; shop: WushuangSnapshot; closePreview?: () => void; hide?: () => void
  clock?: ReactNode
}) {
  const preview = !!closePreview
  const player = game.players.find(p => p.seat === view.viewerSeat)!
  const skill = (id: string) => player.skills?.find(s => s.id === id) ?? {name:id,description:''}
  const opening = shop.phase === 'OpeningTactic'
  const control = (kind: string) => d.shopActions.find(a => a.kind === kind)
  const reroll = control('RerollWushuangShop')
  const lock = control('ToggleWushuangShopLock')
  const finish = control('FinishWushuangShop')
  const offers = [...shop.offers, ...shop.purchasedOffers.filter(p => !shop.offers.some(o => o.id === p.id))]
    .sort((a,b) => position(a) - position(b))
  const prompt = opening ? '请选择一项初始奖励' : '请选择购买商品'
  const rerollText = shop.freeRerolls ? '免费刷新 × ' + shop.freeRerolls : '刷新 · ' + shop.rerollCost + ' 虎符'
  const lockText = shop.isLocked ? '解锁本页' : '锁定本页'
  const lockIcon = <img src={art + (shop.isLocked ? 'roguelike1v1_shop_lock.png' : 'roguelike1v1_shop_unlock.png')} alt=""/>
  const rollPrice = <span>{shop.freeRerolls ? '免×' + shop.freeRerolls : <><Token/>{shop.rerollCost}</>}</span>
  return <section className="battle-market ws-shop" data-opening={opening || undefined}
    aria-label={preview ? '商店预览' : opening ? '开局战法' : '单骑商店'}>
    <div className="ws-hall">
      <img className="ws-title" src={art + (opening ? 'rg1v1_ttl1.png' : 'rg1v1_ttl0.png')}
        alt={opening ? '初始奖励' : '虎符商店'}/>
      {!opening && <>
        <span className="ws-purse" aria-label={shop.tokens + ' 虎符'}><Token/>{shop.tokens}</span>
        {!preview && hide && <button className="ws-fold" aria-label="收起商店" title="收起商店" onClick={hide}/>}
      </>}
      <div className="ws-stock" data-count={offers.length}>
        {offers.map(o => <Offer key={o.id} offer={o} shop={shop} d={d} skill={skill} preview={preview}/>)}
        {!offers.length && <p>本页暂无商品</p>}
      </div>
      {preview ? <>
        <button className="ws-exit" aria-label="返回牌桌" title="返回牌桌" onClick={closePreview}>
          <span className="ws-fold" aria-hidden="true"/>
        </button>
        <div className="ws-preview-note">{clock ?? '暂时无法购买商品'}</div>
        <span className="ws-lock" aria-label={shop.isLocked ? '已锁定' : '未锁定'}>{lockIcon}</span>
        <span className="ws-roll" aria-label={rerollText}>{rollPrice}</span>
      </> : <>
        {view.shopRemainingMilliseconds != null
          ? <Countdown milliseconds={view.shopRemainingMilliseconds} running label="当前商店剩余时间"
            duration={opening ? 15000 : 20000} prompt={prompt}/>
          : <div className="ws-preview-note">{prompt}</div>}
        {!opening && <>
          <button className="ws-exit" aria-label="继续战斗" title="结束购买，继续战斗"
            disabled={d.disabled || !finish} onClick={() => finish && d.submitAction(finish.id)}>结束</button>
          <button className="ws-lock" aria-label={lockText} title={lockText} aria-pressed={shop.isLocked}
            disabled={d.disabled || !lock} onClick={() => lock && d.submitAction(lock.id)}>{lockIcon}</button>
          <button className="ws-roll" aria-label={rerollText} title={rerollText}
            disabled={d.disabled || !reroll} onClick={() => reroll && d.submitAction(reroll.id)}>{rollPrice}</button>
        </>}
      </>}
    </div>
  </section>
}
