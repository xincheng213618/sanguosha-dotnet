import type { CSSProperties } from 'react'
import { cardArt, cardIndex, cardTile } from './art'
import type { CardSnapshot, ObservedCard } from './game/protocol'
import './card-face.css'

// Only the printed illustration is taken from the existing face. All text, indices and rules
// belong to the actual card in the current mode, even when two editions share a painting.
const basic = new Set(['Slash','Peach','Dodge','Alcohol','FireSlash','ThunderSlash'])
const borderless = new Set(['MantianGuohai','ScarletBloodSword'])
// Some original weapon paintings include their printed reach within the illustration.
// Only suppress the footer when it agrees with this edition's actual value.
const printedReach: Record<string,number> = {
  Crossbow:1, QinggangSword:2, StoneAxe:3, ZhangbaSerpentSpear:3, CixiongDoubleSwords:2,
  QinglongCrescentBlade:3, IceSword:2, QilinBow:5, FangtianHalberd:4, GudingBlade:2, ZhuqueFan:4,
  GhostDragonCrescentBlade:3, XingtianAxe:4, ShanheXingtianAxe:4, WushuangHalberd:4, Duanhun:2,
}
const variant: Record<string,string> = { FireSlash:'火', ThunderSlash:'雷', ColdSlash:'冰' }

export function CardFace({ card, kind, label, viewAs, revealedSuit }: {
  card?: CardSnapshot | (ObservedCard & Pick<CardSnapshot,'identityKind' | 'skillMarkLabel'>)
  kind?: string; label?: string; viewAs?:string; revealedSuit?: CardSnapshot['suit']
}) {
  const image = kind || card?.kind
  const known = typeof image === 'string' && image.length > 0
  const info = known ? cardIndex.get(image) : undefined
  const name = label ?? card?.displayName ?? info?.displayName ?? ''
  const tile = known ? cardTile(image) : undefined
  const suit = card?.suit ?? revealedSuit
  const indexed = suit && suit !== 'None'
  const red = suit === 'Diamond' || suit === 'Heart'
  const rank = card?.rankText && /^(?:[2-9AJQK]|10)$/.test(card.rankText)
  const effective = viewAs || card?.identityKind
  const converted = effective && (viewAs || effective !== image) && cardIndex.get(effective)?.displayName
  const lines = converted && converted.length > 2 ? 2 : 1
  const element = known ? variant[image] : ''
  const title = element && name.endsWith('杀') ? '杀' : name
  const stamp = info?.slot ?? info?.categoryName.replace(/牌$/,'')
  const underlay = known && basic.has(image) ? 'basic' : known && borderless.has(image) ? 'wide' : 'scene'
  return <span className={'card-face ' + (known ? 'printed-card' : 'sealed-card')} data-kind={image} role="img"
    aria-label={name || '暗牌'}>
    {known ? <>
      <span className={'face-art ' + (tile ? 'sheet' : underlay)}>
        <img className="card-picture" alt={name} src={tile?.url ?? cardArt(image)}
          style={tile ? {left:-tile.x * 100 + '%',top:-tile.y * 100 + '%'} : undefined}/>
      </span>
      <span className={'face-name ' + (indexed ? 'indexed' : '')}
        style={{fontSize:Math.min(title.length <= 1 ? 33 : 24, (indexed ? 64 : 80)/Math.max(1,title.length)) + 'cqw'}}>
        {title}{element && title === '杀' && <i>{element}</i>}
      </span>
      {stamp && <span className="face-stamp">{stamp.replace('坐骑','骑')}</span>}
      {info?.range && (tile || printedReach[image ?? ''] !== info.range) &&
        <span className="face-range">范围 <b>{info.range}</b></span>}
    </> : <span className="concealed-card">{name && name !== '暗牌' && <b>{name}</b>}</span>}
    {indexed && <span className={'rank' + (red ? ' red' : '')}>
      {rank ? <img src={'/art/Cards/rank-' + (red ? 'red_' : 'black_') + card.rankText + '.png'} alt=""/> :
        card?.rankText && <small>{card.rankText}</small>}
      <img src={'/art/Cards/suit-' + suit.toLowerCase() + '.png'} alt=""/>
    </span>}
    {converted && <span className="as-card" data-view-as={effective} aria-label={'当' + converted}
      style={{'--as-chars':converted.length, '--as-lines':lines,
        '--as-columns':Math.ceil(converted.length / lines)} as CSSProperties}>
      {converted}
    </span>}
    {card?.skillMarkLabel && <span className="card-mark">{card.skillMarkLabel}</span>}
  </span>
}
