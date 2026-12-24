import { useEffect, useState, type CSSProperties } from 'react'
import { CircleArrowUp, Shield, Swords, Timer } from 'lucide-react'
import { CardFace } from './BattleCards'
import type { GameSnapshot, RoomView, WushuangShopOffer, WushuangSnapshot } from './game/protocol'
import type { Decision } from './game/useDecision'

/** Interpolate the last server reading. Only the server can expire a turn. */
export function Countdown({ milliseconds, running, label }: {milliseconds: number; running: boolean; label: string}) {
  const [seconds, show] = useState(() => Math.ceil(milliseconds / 1000))
  useEffect(() => {
    const started = performance.now()
    const update = () => show(Math.max(0, Math.ceil((milliseconds - (running ? performance.now() - started : 0)) / 1000)))
    update()
    if (running) {
      const timer = window.setInterval(update, 250)
      return () => clearInterval(timer)
    }
  }, [milliseconds, running])
  return <span className={'combat-clock' + (seconds <= 5 ? ' urgent' : '')} aria-label={label}>
    <Timer size={16}/>{Math.floor(seconds / 60)}:{String(seconds % 60).padStart(2, '0')}
  </span>
}

const types = { Skill: '技能', Draw: '摸牌', Recover: '回复', MaxHp: '体力上限', Tactic: '战法', Card: '卡牌' }

const graphics = '/art/Wushuang/'
const rank = (quality: number) => Math.max(1,Math.min(4,quality || 1))

export function TacticIcon({id,quality}: {id: number; quality: number}) {
  return <img className="duel-tactic" alt="" src={'/art/Shanhe/' + id + '.png'}
    style={{backgroundImage:'url(' + graphics + 'rogue_zhanfa_bg_' + rank(quality) + '.png)'}}/>
}

// Preserve the original shelf position after a sale. Never derive a purchase
// command from the slot. Only the current private list of actions allows buying.
const position = (offer: WushuangShopOffer) => Number(/:(\d+):offer$/.exec(offer.id)?.[1] ?? Infinity)

function Offer({offer, shop, d, skillName, preview}: {
  offer: WushuangShopOffer; shop: WushuangSnapshot; d: Decision; skillName: (id: string) => string; preview: boolean
}) {
  const [replace, select] = useState('')
  const actions = d.shopActions.filter(a => a.kind === 'BuyWushuangOffer' && a.offerId === offer.id)
  const replacements = actions.filter(a => a.replaceSkillId)
  const chosen = actions.find(a => (a.replaceSkillId ?? '') === replace)
  const purchased = shop.purchasedOffers.some(o => o.id === offer.id)
  const direct = actions.some(a => !a.replaceSkillId)
  const opening = shop.phase === 'OpeningTactic'
  const reason = purchased ? '已购得' : !actions.length ? offer.cost > shop.tokens ? '虎符不足' : '不可选'
    : !chosen ? '请选择替换技能' : ''
  const style = { '--shelf': 'url(' + graphics + 'rogue_award_quality_bg_' + rank(offer.quality) + '.png)' } as CSSProperties
  return <section className={'market-offer quality-' + offer.quality + (purchased ? ' sold' : '')} style={style}>
    <small>{types[offer.kind]}{offer.quality > 1 && ' · ' + '◆'.repeat(Math.min(5, offer.quality))}</small>
    {offer.tacticId != null ? <TacticIcon id={offer.tacticId} quality={offer.quality}/> :
      offer.cardKind ? <CardFace kind={offer.cardKind} label={offer.name}/> :
      <div className="offer-mark" aria-hidden="true">{offer.name[0]}</div>}
    <h3>{offer.name}</h3>
    <p>{offer.description}</p>
    {purchased && <img className="sold-seal" src={graphics + 'rogue1v1_had_buy.png'} alt=""/>}
    {!preview && !!replacements.length && <select aria-label={'替换技能 · ' + offer.name} value={replace}
      onChange={e => select(e.target.value)} disabled={d.disabled}>
      <option value="">{direct ? '装备到空位' : '选择替换技能'}</option>
      {replacements.map(a => <option key={a.id} value={a.replaceSkillId}>替换 {skillName(a.replaceSkillId!)}</option>)}
    </select>}
    {preview ? <b className="offer-price">{purchased ? '已购得' : offer.cost + ' 虎符'}</b> :
      <button className="primary" disabled={d.disabled || !chosen || !!reason}
      onClick={() => chosen && d.submitAction(chosen.id)}>
      {reason || (opening ? '选取战法' : (replace ? '替换' : '购买') + ' · ' + offer.cost + ' 虎符')}
    </button>}
  </section>
}

export function BattleMarket({game, view, d, shop, closePreview}: {
  game: GameSnapshot; view: RoomView; d: Decision; shop: WushuangSnapshot; closePreview?: () => void
}) {
  const preview = !!closePreview
  const player = game.players.find(p => p.seat === view.viewerSeat)!
  const skillName = (id: string) => player.skills?.find(s => s.id === id)?.name ?? id
  const opening = shop.phase === 'OpeningTactic'
  const control = (kind: string) => d.shopActions.find(a => a.kind === kind)
  const reroll = control('RerollWushuangShop')
  const upgrade = control('UpgradeWushuangShop')
  const lock = control('ToggleWushuangShopLock')
  const finish = control('FinishWushuangShop')
  const offers = [...shop.offers, ...shop.purchasedOffers.filter(p => !shop.offers.some(o => o.id === p.id))]
    .sort((a,b) => position(a) - position(b))
  return <section className="battle-market" aria-label={preview ? '商店预览' : opening ? '开局战法' : '单骑商店'}>
    <div className="market-head">
      <div><small>单骑无双　/　{player.generalName}</small><h2>{preview ? '商店预览' : opening ? '择定战法' : '战前补给'}</h2></div>
      <div className="market-level">
        {shop.experienceToNextLevel > 0 && <span>等级 {shop.level}　历练 {shop.experience} / {shop.experienceToNextLevel}</span>}
        <b><img src={graphics + 'roguelike1v1_hufu_icon.png'} alt=""/> {shop.tokens} 虎符</b>
        {preview && <span>仅供查看 · 对局计时继续</span>}
        {preview && <Countdown milliseconds={shop.remainingMilliseconds} running={!!view.clockRunning} label="比赛剩余时间"/>}
        {view.shopRemainingMilliseconds != null && <Countdown milliseconds={view.shopRemainingMilliseconds}
          running={true} label="当前商店剩余时间"/>}
      </div>
    </div>
    {!opening && <div className="market-loadout">
      <span><Swords size={16}/> 所携技能 {shop.extraSkillIds.length}/{shop.extraSkillCapacity}</span>
      {shop.extraSkillIds.map(id => <b key={id}>{skillName(id)}</b>)}
      {!!shop.tacticIds.length && <span><Shield size={16}/> 战法</span>}
      {shop.tacticIds.map(id => {
        const tactic = view.wushuangTactics?.find(t => t.id === id)
        return <b key={id} title={tactic?.description}><TacticIcon id={id} quality={tactic?.quality ?? 1}/>{tactic?.name ?? '战法 ' + id}</b>
      })}
    </div>}
    <div className="market-grid">
      {offers.map(o => <Offer key={o.id} offer={o} shop={shop} d={d} skillName={skillName} preview={preview}/>)}
      {!offers.length && <p className="market-empty">本页暂无商品，进入下次补给时可查看新货。</p>}
    </div>
    <footer>
      {preview && <button className="primary" onClick={closePreview}>返回牌桌</button>}
      {!preview && !opening && <>
        <button className="secondary" disabled={d.disabled || !reroll} onClick={() => reroll && d.submitAction(reroll.id)}>
          <img src={graphics + 'roguelike1v1_shop_refresh.png'} alt=""/>{shop.freeRerolls ? '免费刷新 × ' + shop.freeRerolls : '刷新 · ' + shop.rerollCost + ' 虎符'}
        </button>
        {upgrade && <button className="secondary" disabled={d.disabled} onClick={() => d.submitAction(upgrade.id)}>
          <CircleArrowUp size={17}/>升级 · {shop.levelUpCost} 虎符
        </button>}
        <button className="secondary" aria-pressed={shop.isLocked} disabled={d.disabled || !lock}
          onClick={() => lock && d.submitAction(lock.id)}>
          <img src={graphics + (shop.isLocked ? 'roguelike1v1_shop_unlock.png' : 'roguelike1v1_shop_lock.png')} alt=""/>
          {shop.isLocked ? '解锁本页' : '锁定本页'}
        </button>
      </>}
      {!preview && finish && <button className="primary" disabled={d.disabled} onClick={() => d.submitAction(finish.id)}>
        {opening ? '跳过战法' : '继续战斗'}
      </button>}
    </footer>
  </section>
}
