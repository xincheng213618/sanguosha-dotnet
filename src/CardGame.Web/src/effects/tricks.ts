import type { BattleCue } from '../game/protocol'
import { flyingCard } from './inscriptions'
import type { Layout, Spot } from './layout'
import { mix, out, particles, pi, pulse } from './motion'
import { arrow, banner, dust, judgeSeal, link, petal } from './ornaments'
import { duelSword, wardArc, warShield } from './trickArt'
import { randomStream } from './textures'
import { clamp } from './timeline'

function barrage(layout: Layout, start: Spot, targets: Spot[], p: number, seed: number) {
  const { stage, size } = layout
  const shaft = stage.texture('arrow', arrow)
  const light = stage.brush('spark')
  const rand = randomStream(seed + 647)
  const count = targets.length > 4 ? 4 : 7
  for (const target of targets) {
    for (let i = 0; i < count; ++i) {
      const t = (p - (0.06 * i + 0.09 * rand())) / 0.57
      const drift = rand() - 0.5
      const dx = target.x - start.x + drift * target.w * 0.86
      const dy = target.y - start.y + (rand() - 0.5) * target.h * 0.7
      const crest = Math.min(size * (0.77 + rand()), Math.hypot(dx, dy) * 0.22,
        Math.max(0.23 * size, Math.min(start.y, target.y) - 0.56 * size))
      if (t <= 0 || t >= 1) continue
      // The arrowhead follows the derivative of its own ballistic path.
      const skew = drift * size * 0.73
      const x = start.x + dx * t + 4 * skew * t * (1 - t)
      const y = start.y + dy * t - 4 * crest * t * (1 - t)
      const angle = Math.atan2(dy - 4 * crest * (1 - 2 * t), dx + 4 * skew * (1 - 2 * t))
      const w = size * (0.51 + 0.23 * Math.sin(pi * t) + 0.14 * drift)
      const alpha = pulse(t, 0.21, 0.18)
      const tx = x - Math.cos(angle) * w * 0.64
      const ty = y - Math.sin(angle) * w * 0.64
      stage.draw(light, tx, ty, w * 2.1, w * 0.22, angle, alpha * 0.76, true)
      stage.draw(shaft, x, y, w, w * 0.18, angle, alpha)
      stage.draw(light, x + Math.cos(angle) * w * 0.39, y + Math.sin(angle) * w * 0.39,
        w * 0.46, w * 0.14, angle, alpha * 0.78, true)
    }
  }
}

function tether(layout: Layout, a: Spot, b: Spot, p: number) {
  const { stage, size } = layout
  const dx = b.x - a.x
  const dy = b.y - a.y
  const length = Math.hypot(dx, dy)
  if (length < 1) return
  const count = 2 * Math.ceil(length / (size * 0.46))
  const inward = dx * (layout.center.y - a.y) - dy * (layout.center.x - a.x) < 0 ? -1 : 1
  const swing = inward * Math.min(size, length * 0.57) * (0.23 + 0.39 * Math.sin(p * 14) * (1 - p) + 0.12 * p)
  const links = stage.texture('link', () => link(false))
  const edge = stage.texture('link-near', () => link(true))
  const glow = stage.brush('halo')
  for (const [pass, texture] of [links, links, edge].entries()) {
    for (let i = 0; i <= count; ++i) {
      if (i % 2 !== pass % 2) continue
      const t = i / count
      const life = clamp((p - Math.abs(t - 0.5) * 0.62) / 0.15) * clamp((1 - p) / 0.28)
      if (!life) continue
      const drift = Math.sin(t * pi) * swing
      const x = mix(a.x, b.x, t) - dy / length * drift
      const y = mix(a.y, b.y, t) + dx / length * drift
      const slope = pi * swing * Math.cos(t * pi) / length
      const angle = Math.atan2(dy + dx * slope, dx - dy * slope)
      const w = length / count * 1.54 * Math.hypot(1, slope)
      if (!pass) stage.draw(glow, x, y, w * 2.3, w * 1.3, angle, life * 0.61, true)
      stage.draw(texture, x, y, w, w * (pass === 1 ? 0.23 : 0.59), angle, life)
    }
  }
  for (const end of [a, b]) {
    const alpha = pulse((p - 0.28) / 0.63)
    stage.draw(stage.brush('star'), end.x, end.y, size * 1.3, size * 0.75, p * 1.4, alpha * 0.86, true)
  }
}

// The crossing point is on the steel, a little past the centre of each
// sword. The two hilts recoil from this point rather than striking a seat.
function crossBlades(layout: Layout, cue: BattleCue, center: Spot, p: number, reply: boolean) {
  const { stage, size } = layout
  const x = center.x
  // Responses share a row with the previous play. Keep both hilts clear
  // of the captions identifying who played each card.
  const y = center.y - (reply ? center.h * .16 : size * .03)
  const meet = .36
  const enter = clamp(p / meet)
  const close = enter * enter
  const after = clamp((p - meet) / (1 - meet))
  const strength = pulse(p, .18, .26)
  const hit = pulse((p - meet + .04) / .48, .12, .74)
  const reach = reply ? Math.min(size * 1.46, center.w * 1.5) : size * 2.06
  const origin = layout.seat(cue.originSeat ?? cue.sourceSeat)
  const opponent = cue.duelOpponentSeat ?? cue.targetSeats?.[0]
  const other = opponent == null ? center : layout.seat(opponent)
  const approach = origin.x === other.x ? (origin.y < other.y ? 1 : -1) : (origin.x < other.x ? 1 : -1)
  const recoil = Math.sin(after * pi * 3.5) * (1 - after) ** 3
  const sword = stage.texture('duelSword', duelSword)
  for (const side of [-approach, approach]) {
    const incoming = side === approach
    const tone = incoming ? 'gold' : 'ice'
    const attack = reply && !incoming ? 1 : close
    const angle = -side * (.05 + .67 * attack + .15 * recoil - .23 * after ** 3)
    const inset = reach * (.15 + .05 * recoil)
    const sweep = reach * (1 - attack + .38 * after ** 3)
    const xx = x - side * (inset * Math.cos(angle) + sweep)
    const yy = y - side * inset * Math.sin(angle) + .16 * sweep
    const steel = side * reach * .14
    stage.draw(stage.brush('ink'), xx, yy, reach * .98, reach * .19, angle, strength)
    stage.draw(stage.brush('swipe', tone), xx + steel * Math.cos(angle), yy + steel * Math.sin(angle),
      side * reach * .96, reach * .26, angle,
      strength * (.68 - after * .42), true)
    stage.draw(sword, xx, yy, side * reach, reach * 176 / 768, angle, strength)
    const light = side * reach * (.48 - .35 * attack - .24 * after)
    stage.draw(stage.brush('spark', tone), xx + Math.cos(angle) * light, yy + Math.sin(angle) * light,
      reach * .58, reach * .06, angle, strength, true)
  }
  if (hit > 0) {
    stage.draw(stage.brush('star'), x, y, reach * 1.26, reach * .51, -.11, hit, true)
    stage.draw(stage.brush('halo'), x, y, reach * .57, reach * .51, 0, hit * .68, true)
  }
  if (after > 0) particles(stage, 'gold', x, y, reach * .78, after, cue.sequence, reply ? 16 : 32)
}

// Only light the edges of the trick here. The target's fire and HP loss
// belong to a subsequent, authoritative Damage event.
function kindle({ stage, size }: Layout, center: Spot, p: number, seed: number) {
  const rand = randomStream(seed + 441)
  const life = pulse(p, .14, .32)
  const width = Math.min(center.w, size)
  const y = center.y + width * .51
  const glow = stage.brush('halo', 'fire')
  const sparks = stage.brush('spark', 'fire')
  stage.draw(glow, center.x, y, width * 2, width * .67, 0, life * .68, true)
  for (const side of [-1, 1]) {
    const x = center.x + side * width * .48
    stage.draw(glow, x, y - width * .14, width * .78, width * 1.1, 0, life * .6, true)
    for (let i = 0; i < 12; i++) {
      const t = (p * 1.32 + rand()) % 1
      const lift = Math.sin(t * pi)
      const dx = rand() * .21 + lift * .08 + .12 * Math.sin(8 * t + i)
      const h = width * (.47 + rand() * .48) * (1 - t * .65)
      const opacity = life * pulse(t, .14, .6)
      const xx = x + side * width * dx
      const yy = y - width * t * .96
      stage.draw(stage.brush('ember', 'fire', i % 3), xx, yy, side * h * .48, h,
        side * .26 * Math.cos(t * 5), opacity, i % 3 !== 0)
      stage.draw(sparks, xx + side * width * .17, yy - .4 * width * lift, width * .13, width * .04,
        pi * .52, opacity, true)
    }
  }
}

function garden(layout: Layout, center: Spot, targets: Spot[], p: number, seed: number) {
  if (p <= 0) return
  const { stage, size } = layout
  const rand = randomStream(seed + 532)
  const bloom = stage.texture('peach-flower', petal)
  const breeze = stage.brush('swipe', 'jade')
  // A pair of flowers opens along the diagonal of the card. Only petals
  // carry out to the seats. Green recovery and +HP wait for actual healing.
  for (const side of [-1, 1]) {
    const t = (p - (side > 0 ? .07 : 0)) / .92
    const life = pulse(t, .23, .57)
    const r = size * (side > 0 ? .31 : .25) * out(t * 3)
    const x = center.x + side * (center.w * .48 + r * .6)
    const y = center.y - side * size * (.12 + t * .26)
    for (let i = 0; i < 5; i++) {
      const angle = 2 * pi * i / 5 + t * side
      stage.draw(bloom, x + r * .42 * Math.cos(angle), y + r * .42 * Math.sin(angle),
        r, r * .78, angle, life)
    }
    stage.draw(stage.brush('star'), x, y, r * 1.72, r * 1.26, t, life, true)
  }
  for (const target of targets) {
    const phase = rand() * pi * 2
    const wind = size * Math.sin(p * pi * 2 + phase) * 0.38
    const arrival = out((p - .04) / .65)
    const xx = mix(center.x, target.x, arrival)
    const yy = mix(center.y, target.y, arrival)
    stage.draw(breeze, xx - wind, yy + size * (0.54 - p), size * (1.22 + 0.58 * rand()), -size * 0.76,
      0.54 * Math.sin(p * 4 + phase), pulse(p, .32, .53) * 0.42, true)
    for (let i = 0; i < 13; ++i) {
      const t = (p - rand() * 0.21) / (0.55 + rand() * 0.24)
      const a = rand() * pi * 2
      const w = size * (0.081 + 0.126 * rand())
      if (t <= 0 || t >= 1) continue
      const x = xx + size * (.8 * Math.cos(a) + Math.sin(a + t * pi) * .47) * arrival + wind
      const y = yy + size * (t * 1.88 - .97 + .14 * Math.sin(a + t * 6)) * arrival
      stage.draw(bloom, x, y, w, w * 0.74 * Math.sin(a + t * 9), a + t * 3, pulse(t))
    }
  }
}

// The rush stops short of the portraits. A later response or damage cue
// decides what happened to each seat, independently of the formation.
function assault({ stage, size }: Layout, center: Spot, targets: Spot[], p: number) {
  const cloud = stage.texture('dust', dust)
  const shield = stage.texture('warShield', warShield)
  const flag = stage.texture('pennant', banner)
  const shadow = stage.brush('ink')
  const advance = out((p - .04) / .83)
  const life = pulse(p, .21, .35)
  const x = center.x
  const y = center.y + size * (.53 * advance - .38)
  const sizeScale = size * (.4 + advance * .62)
  // The outriders break the first line of dust into separate trails.
  for (const [index, target] of targets.entries()) {
    const t = (p - .08 - .038 * (index % 3)) / .83
    if (t <= 0 || t >= 1) continue
    const near = .88 * out(t)
    const xx = mix(x, target.x, near)
    const yy = mix(y, target.y + .23 * target.h, near)
    const width = size * (.72 + near * 1.03)
    const a = pulse(t, .24, .43)
    const angle = .17 * Math.sin(index * 7 + 3 * t)
    stage.draw(shadow, xx, yy + width * .08, width, width * .23, angle, a * .49)
    stage.draw(cloud, xx, yy - t * size * .08, index % 2 ? width : -width, width * .49, angle, a * .7)
  }
  stage.draw(shadow, x, y + sizeScale * .33, sizeScale * 4.1, sizeScale * .94, -.03, life * .64)
  // Stagger both the spacing and the stride. The two outer ranks pass
  // behind the centre standard and the foremost shield.
  for (const i of [-2,2,-1,1,0]) {
    const offset = Math.abs(i)
    const stride = Math.sin(p * 14 + i * 1.8)
    const h = sizeScale * (1.08 - offset * .17)
    const xx = x + i * sizeScale * (.39 + .21 * advance)
    const yy = y + h * (.055 * stride - offset * .12)
    const angle = .09 * i + .065 * stride
    if (i === 0 || offset === 2) {
      const a = angle + .05 * Math.sin(p * 13 + i)
      stage.draw(flag, xx + .25 * h * i, yy - h * .6, h * (.77 + stride * .05), h * 1.27, a, life)
    }
    stage.draw(cloud, xx, yy + h * .12, h * 2, h * 1.4, angle, life * .72)
    stage.draw(shield, xx, yy + h * .12, h * .84, h * 1.02, angle, life)
    stage.draw(cloud, xx, yy + h * .56, h * (1.5 + .32 * stride), h * .57, angle, life * .63)
  }
}

// The direction of the response is public. Old replays with no chain
// metadata show the ward, but don't claim either success or restoration.
function counterspell({ stage, size }: Layout, center: Spot, cue: BattleCue, p: number) {
  const x = center.x
  const scale = Math.min(size, center.h * .68)
  const y = center.y - scale * .11
  const release = out((p - .49) / .47)
  const restore = cue.effectNullified === false
  const contract = cue.effectNullified === true ? release : 0
  const w = scale * (.83 + 1.05 * out(p * 3.2) + .42 * release)
  const h = w * (1 - .94 * contract)
  const angle = restore ? -1.58 * out(p * 1.7) : .72 * out(p * 2.2) + 1.44 * p
  const strength = pulse(p, .22, .28)
  const ring = stage.texture('wardArc', wardArc)
  const flare = stage.brush('star','ice')
  const wave = stage.brush('wave','ice')
  stage.draw(stage.brush('ink'), x, y, w * 1.24, h * .56, -.03, strength * .57)
  stage.draw(wave, x, y, w * 1.42, h * 1.42, -.05, strength * .78, true)
  for (const side of [-1,1]) {
    const split = restore ? -side * scale * .74 * release : 0
    const radius = w * (.47 - .4 * contract)
    const xx = side * Math.cos(angle - .57 * pi) * radius
    const yy = side * Math.sin(angle - .57 * pi) * radius
    stage.draw(ring, x + split, y, side * radius * 2, side * radius * 2, angle, strength * (1 - release * .82))
    stage.draw(flare, x + split + xx, y + yy, w * .52, w * .36, angle, strength * (1 - release), true)
  }
  if (cue.effectNullified == null) return
  const light = pulse((p - .4) / .56, .3, .48)
  const tone = restore ? 'gold' : 'ice'
  stage.draw(stage.brush('swipe',tone), x, y, w * (1.33 - .46 * release), .21 * h,
    restore ? -.81 : -.04, light, true)
  stage.draw(stage.brush('star',tone), x, y, w * .94, w * .52, restore ? -.81 : -.04, light, true)
  if (restore) particles(stage, 'gold', x, y, scale * 1.26, (p - .5) * 2, cue.sequence, 20)
}

export function judgment(layout: Layout, cue: BattleCue, p: number) {
  const { stage, size, anchors } = layout
  const center = layout.landing(cue)
  if (cue.judgmentStage && cue.judgmentStage !== 'Resolved') {
    // No second face is in the row yet. Keep the seal beside a lone
    // request card until a resolved judgment actually opens a new slot.
    const w = Math.min(size * .6, center.w * .8) * (.72 + .28 * out(p * 3))
    const x = center.x > layout.center.x
      ? Math.max(center.x, layout.center.x + .56 * (layout.center.w + w)) : center.x
    const turn = cue.judgmentStage === 'Replaced' ? -.35 : .12
    stage.draw(stage.texture('judgment', judgeSeal), x, center.y, w, w * 1.4,
      turn * (1 - out(p * 4)), pulse(p))
    return
  }
  if (!cue.publicCard || p >= 0.87) return
  const open = p > 0.29
  const settle = out((p - 0.68) / 0.19)
  const w = mix(size * (0.68 + out(2.7 * p) * 0.53), center.w, settle)
  const y = center.y - size * 0.12 * Math.sin(pi * p / 0.87)
  const art = open ? flyingCard(stage, cue, anchors.cardArt) : stage.texture('judgment', judgeSeal)
  const tilt = open ? -1.53 * (1 - out((p - 0.29) / 0.23)) : 1.53 * (p / 0.29) ** 2
  const alpha = clamp(p * 9)
  const flash = pulse((p - 0.27) / 0.51, 0.23, 0.56)
  stage.draw(stage.brush('halo'), center.x, y, w * 2.56, w * 2.55, 0, flash, true)
  stage.face(art, center.x, y, w, -0.11 * (1 - out(p * 2)), tilt, alpha)
  stage.draw(stage.brush('star'), center.x + w * 0.44, y - w * 0.63, w * 0.94, w * 0.86, 0, flash * 0.78, true)
  if (open) particles(stage, 'gold', center.x, y, size * 1.34, (p - 0.29) / 0.58, cue.sequence)
}

export function trick(layout: Layout, cue: BattleCue, progress: number, center: Spot) {
  const p = (progress - 0.16) / 0.84
  if (cue.duelOpponentSeat != null && cue.kind === 'Response') {
    if (p > 0) crossBlades(layout, cue, center, p, true)
    return true
  }
  // Recasting a chain has no targets. Never invent a self-target in this case.
  const targets = (cue.targetSeats ?? []).map(id => layout.seat(id))
  switch (cue.cardKind) {
    case 'ArrowBarrage': barrage(layout, layout.seat(cue.sourceSeat), targets, p, cue.sequence); break
    case 'IronChain':
      if (targets.length === 1) tether(layout, center, targets[0], p)
      else for (let i = 1; i < targets.length; i++) tether(layout, targets[i - 1], targets[i], p)
      break
    case 'Duel': if (p > 0) crossBlades(layout, cue, center, p, false); break
    case 'FireAttack': if (p > 0) kindle(layout, center, p, cue.sequence); break
    case 'PeachGarden': garden(layout, center, targets, p, cue.sequence); break
    case 'Nullification': if (p > 0) counterspell(layout, center, cue, p); break
    case 'BarbarianAssault': if (p > 0) assault(layout, center, targets, p); break
    default: return false
  }
  return true
}
