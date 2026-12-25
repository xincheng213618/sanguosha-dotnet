import type { BattleCue } from '../game/protocol'
import { cardIndex, cardTile, playedCardName } from '../art'
import type { Stage } from './stage'
import { paper, randomStream } from './textures'
import type { BattleAnchors } from './timeline'

const calligraphy = '"Ma Shan Zheng", STXingkai, STKaiti, KaiTi, "Kaiti SC", "Noto Serif SC", serif'

export function faceAssets(stage: Stage, cue: BattleCue, cardArt: BattleAnchors['cardArt']) {
  const card = cue.publicCard
  const art = stage.image(cardArt(cue.cardKind || card?.kind || ''))
  const suit = card?.suit ?? cue.revealedSuit
  if (!suit || suit === 'None') return { art }
  const red = suit === 'Heart' || suit === 'Diamond'
  return {
    art,
    rank: card?.rankText ? stage.image(cardArt('rank-' + (red ? 'red_' : 'black_') + card.rankText)) : undefined,
    suit: stage.image(cardArt('suit-' + suit.toLowerCase())),
  }
}

export function flyingCard(stage: Stage, cue: BattleCue, cardArt: BattleAnchors['cardArt']) {
  const card = cue.publicCard
  const { art, suit, rank } = faceAssets(stage, cue, cardArt)
  const kind = cue.cardKind || card?.kind || ''
  const tile = cardTile(kind)
  const info = cardIndex.get(kind)
  const title = playedCardName(cue) || cue.label
  return stage.texture(`card/${kind}/${art?.src}/${title}/${suit?.src}/${rank?.src}`, () => {
    const c = paper(186, 260)
    c.beginPath()
    c.roundRect(0, 0, 186, 260, 8)
    c.clip()
    if (tile && art) {
      // Share a single decoded image with the DOM. Compose only cards actually
      // played, once per face, without encoding dozens of PNGs in the lobby.
      const w = art.naturalWidth / 3, h = art.naturalHeight / 3
      const paperTone = c.createLinearGradient(0,0,186,260)
      paperTone.addColorStop(0,'#fff8e8')
      paperTone.addColorStop(.6,'#f5e5cc')
      paperTone.addColorStop(1,'#d8bc93')
      c.fillStyle = paperTone
      c.fillRect(0,0,186,260)
      c.strokeStyle='#664727'
      c.lineWidth=2
      c.strokeRect(4,4,178,252)
      c.save()
      c.globalCompositeOperation='multiply'
      c.drawImage(art,tile.x*w,tile.y*h,w,h,17,65,152,152)
      c.restore()
      c.textAlign='center'
      c.fillStyle=kind==='FireSlash'?'#9c2413':kind==='ThunderSlash'?'#352353':kind==='ColdSlash'?'#114f71':'#271608'
      c.font=`40px ${calligraphy}`
      c.fillText(title,suit ? 106 : 93,51,suit ? 126 : 158)
      const tag=(info?.slot ?? info?.categoryName ?? '').replace(/牌$/,'').replace('坐骑','骑')
      c.font=`20px ${calligraphy}`
      if (tag) {
        c.fillStyle=c.strokeStyle='#8d3423'
        c.lineWidth=1
        c.strokeRect(14,221,51,25)
        c.fillText(tag,39,242,47)
      }
      if (info?.range) {
        c.fillStyle='#602614'
        c.fillText('范围 ' + info.range,133,242,76)
      }
    } else if (art) c.drawImage(art, 0, 0, 186, 260)
    else {
      c.fillStyle = '#e5d4ae'
      c.fillRect(0, 0, 186, 260)
      c.fillStyle = '#271e1a'
      c.textAlign = 'center'
      c.font = `bold 80px ${calligraphy}`
      c.fillText(title, 93, 156, 158)
    }
    if (rank) c.drawImage(rank, 9, 14, 28, 25)
    if (suit) c.drawImage(suit, 9, 44, 28, 25)
    return c.canvas
  })
}

export function cutIn(stage: Stage, actor: HTMLImageElement) {
  return stage.texture('actor/' + actor.src, () => {
    const c = paper(540, 410)
    const rand = randomStream(9661)
    // An irregular, feathered ink mask. Keep the upper part of the portrait in
    // frame when a tall composition has to fill the wide strip.
    const mask = c.createLinearGradient(0, 0, 540, 0)
    mask.addColorStop(0, '#0000')
    mask.addColorStop(0.24, '#000')
    mask.addColorStop(0.76, '#000')
    mask.addColorStop(1, '#0000')
    c.fillStyle = mask
    let fibre = 0
    for (let x = 0; x < 540; ++x) {
      const t = x / 540
      fibre = fibre * 0.84 + 9 * (rand() - 0.5)
      const top = (1 - t) * 50 + Math.sin(6 * t) * 8 + fibre + 6 * rand()
      c.fillRect(x, top, 1, 336 + 5 * rand())
    }
    const ends = c.createLinearGradient(0, 0, 0, 410)
    ends.addColorStop(0, '#0000')
    ends.addColorStop(0.22, '#000')
    ends.addColorStop(0.72, '#000')
    ends.addColorStop(1, '#0000')
    c.globalCompositeOperation = 'destination-in'
    c.fillStyle = ends
    c.fillRect(0, 0, 540, 410)
    c.globalCompositeOperation = 'source-in'
    const scale = Math.max(540 / actor.naturalWidth, 410 / actor.naturalHeight)
    const w = actor.naturalWidth * scale
    const h = actor.naturalHeight * scale
    c.drawImage(actor, (540 - w) / 2, (410 - h) * 0.16, w, h)
    return c.canvas
  })
}

export function titleInk(stage: Stage, text: string, actor: string) {
  return stage.texture('skill/' + text + '/' + actor, () => {
    const c = paper(660, 286)
    const gold = c.createLinearGradient(0, 10, 0, 215)
    gold.addColorStop(0, '#ffdb8a')
    gold.addColorStop(0.42, '#fffde8')
    gold.addColorStop(0.78, '#ffce72')
    gold.addColorStop(1, '#af5a1d')
    c.textAlign = 'center'
    c.font = `bold 176px ${calligraphy}`
    c.save()
    c.transform(1, -0.044, -0.11, 1, 21, 0)
    c.strokeStyle = '#24120c'
    c.lineWidth = 9
    c.lineJoin = 'round'
    c.strokeText(text, 325, 185, 605)
    c.shadowColor = '#feab5377'
    c.shadowBlur = 19
    c.fillStyle = gold
    c.fillText(text, 325, 185, 605)
    c.restore()
    c.font = `bold 42px ${calligraphy}`
    c.fillStyle = '#ffe6b5'
    c.shadowColor = '#020701'
    c.shadowBlur = 8
    c.fillText([...actor].join(' '), 330, 255, 550)
    return c.canvas
  })
}

export function amountInk(stage: Stage, text: string, positive: boolean) {
  return stage.texture('hp/' + text + '/' + positive, () => {
    const c = paper(236, 168)
    c.transform(1, -0.085, -0.12, 1, 11, 0)
    c.textAlign = 'center'
    c.font = /^[+−0-9]+$/.test(text) ? 'bold 128px Georgia, serif' : `bold 94px ${calligraphy}`
    c.lineWidth = 10
    c.lineJoin = 'round'
    c.strokeStyle = positive ? '#05372b' : '#410909'
    c.shadowColor = '#0e0305'
    c.shadowBlur = 12
    c.shadowOffsetY = 6
    c.strokeText(text, 114, 127, 205)
    c.shadowBlur = 0
    c.shadowOffsetY = 0
    c.lineWidth = 3
    c.strokeStyle = positive ? '#53ffb4' : '#ffa145'
    c.strokeText(text, 114, 127, 205)
    const gradient = c.createLinearGradient(0, 31, 0, 120)
    gradient.addColorStop(0, '#fffce5')
    gradient.addColorStop(0.32, positive ? '#9dffce' : '#ffdd8c')
    gradient.addColorStop(1, positive ? '#0ee3ae' : '#fd381f')
    c.fillStyle = gradient
    c.fillText(text, 114, 127, 205)
    return c.canvas
  })
}
