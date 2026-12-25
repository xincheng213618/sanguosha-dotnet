import { useLayoutEffect, useRef, type CSSProperties } from 'react'
import { Zap } from 'lucide-react'
import { cardLabel } from './BattleCards'
import { equipmentOrder, EquipmentStrip } from './EquipmentStrip'
import { link } from './effects/ornaments'
import { judgmentMark } from './game/playerNotes'
import type { CardSnapshot, PlayerSnapshot } from './game/protocol'

// The same overlapping front and back links as the flying tether. A settled
// portrait needs only one raster, even on a table without a WebGL context.
let chain: HTMLCanvasElement | undefined
function chainStrip() {
  if (chain) return chain
  const strip = document.createElement('canvas')
  strip.width = 940
  strip.height = 86
  const pen = strip.getContext('2d')
  if (!pen) return
  const ring = link(false)
  for (const [pass, texture] of [ring, ring, link(true)].entries()) {
    const h = pass === 1 ? 36 : 86
    for (let i = pass % 2; i <= 10; i += 2)
      pen.drawImage(texture, i * 94 - 72, (86 - h) / 2, 144, h)
  }
  return chain = strip
}

export function PortraitChain() {
  const canvas = useRef<HTMLCanvasElement>(null)
  useLayoutEffect(() => {
    const strip = chainStrip()
    if (strip) canvas.current?.getContext('2d')?.drawImage(strip,0,0)
  },[])
  return <canvas className="portrait-chain" ref={canvas} width={940} height={86} role="img" aria-label="连环"/>
}

export function JudgmentMarks({player:p, self, inspect}: {player:PlayerSnapshot; self?:boolean; inspect:()=>void}) {
  if (!p.isJudgmentAreaAbolished && !p.judgment.length) return null
  return <button type="button" className={'judgment-marks' + (self ? ' mine' : '')}
      aria-label={(self ? '我的' : p.generalName + '的') + '判定区'} onClick={inspect}>
    {p.isJudgmentAreaAbolished && <span className="abolished" title="判定区已废除">废</span>}
    {p.judgment.map(card => {
      const mark = judgmentMark(card)
      return <span key={card.id} data-fx-card-id={card.id} title={cardLabel(card)} role="img" aria-label={mark.label}>
        {card.kind === 'Lightning' && !card.qinJudgmentSlot ? <Zap aria-hidden="true"/> : mark.glyph}
      </span>
    })}
  </button>
}

export function VisibleGear({cards, label, inspect}: {cards:CardSnapshot[]; label:string; inspect:()=>void}) {
  return <button type="button" className="equipped" onClick={inspect} aria-label={label + '装备'}
      style={{'--rows': cards.length} as CSSProperties}>
    {[...cards].sort((a,b)=>equipmentOrder(a)-equipmentOrder(b)).map(c=>
      <EquipmentStrip key={c.id} card={c} compact/>)}
  </button>
}
