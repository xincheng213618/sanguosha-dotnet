import type { BattleCue } from '../game/protocol'
import { targetMove } from '../game/movement'
import { amountInk, cutIn, flyingCard, titleInk } from './inscriptions'
import type { Layout, Spot } from './layout'
import { mix, out, particles, pi, pulse } from './motion'
import type { Stage } from './stage'
import { randomStream, type Tone } from './textures'
import { bladeTiming, clamp, isSlash, type Beat } from './timeline'
import { judgment, trick } from './tricks'

function element(cue: BattleCue): Tone {
  switch (cue.kind === 'Damage' && cue.nature ? cue.nature : cue.cardKind || cue.nature) {
    case 'FireAttack':
    case 'FireSlash':
    case 'Fire': return 'fire'
    case 'ThunderSlash':
    case 'Lightning':
    case 'Thunder': return 'thunder'
    case 'Dodge':
    case 'ColdSlash':
    case 'Cold':
    case 'Nullification': return 'ice'
    case 'Peach':
    case 'PeachGarden': return 'jade'
    default: return 'gold'
  }
}

function deal(layout: Layout, cue: BattleCue, age: number, at: number, origin?: Spot) {
  const { stage, anchors } = layout
  const center = layout.landing(cue)
  const reveal = cue.kind === 'PublicReveal'
  const p = clamp(age / at)
  const tone = reveal ? 'gold' : element(cue)
  const s = layout.size
  if (p === 1) {
    const after = (age - at) / 0.18
    stage.draw(stage.brush('halo', tone), center.x, center.y, s * (1 + after), s * 0.39, 0, pulse(after) * 0.7, true)
    return center
  }
  const k = 1 - (1 - p) ** 2.2
  const start = origin ? layout.absolute(origin) : layout.seat(cue.sourceSeat)
  const x = mix(start.x, center.x, k)
  const y = mix(start.y, center.y, k) - Math.sin(pi * k) * 0.46 * s
  const side = start.x < center.x ? 1 : -1
  const sway = Math.sin(pi * p) * side
  const roll = 0.20 * sway + side * 0.07 * (1 - p)
  const dest = Math.min(center.w, center.h / 1.4, s * 0.96)
  const w = mix(origin ? start.w : s * 0.32, dest, k) + s * 0.16 * Math.sin(pi * p)
  const alpha = origin ? 1 : clamp(p * 8)
  // Showing a card is not using it. Turn it over on its way out of the
  // revealing player's hand, without looking up a private rank or card ID.
  const hidden = reveal && p < .45
  const tilt = !reveal ? .72 * sway : side * (hidden
    ? 1.55 * (p / .45) ** 2
    : -1.55 * (1 - out((p - .45) / .55)))
  const art = hidden ? stage.back() : flyingCard(stage, cue, anchors.cardArt)
  stage.draw(stage.brush('halo', tone), x, y, w * 2.45, w * 2.66, roll, 0.56 * alpha, true)
  stage.face(art, x, y, w, roll, tilt, alpha)
  stage.draw(stage.brush('star', tone), x + (p - 0.5) * w, y - w * 0.65, s * 0.63, s * 0.43, roll, pulse(p) * 0.82, true)
  return center
}

function blade(layout: Layout, start: Spot, target: Spot, age: number, tone: Tone, seed: number, relay = false) {
  const { stage, size } = layout
  const attack = relay ? 0.27 : bladeTiming.impact - bladeTiming.start
  const p = clamp(age / attack)
  const alpha = pulse(age / (attack + 0.145), 0.18, 0.29)
  if (alpha <= 0) return
  const dx = target.x - start.x
  const dy = target.y - start.y
  const distance = Math.hypot(dx, dy)
  if (distance < 1) return
  // One uninterrupted direction, regardless of obstacles or seat positions.
  // The leading edge grows transversely even when the seats are adjacent.
  const direction = Math.atan2(dy, dx)
  const k = p * p * (2 - p)
  const amount = size * (0.58 + 0.88 * Math.sin(p * pi * 0.65)) * (relay ? 0.71 : 1)
  const headX = start.x + dx * k
  const headY = start.y + dy * k
  const trail = Math.min(k, size * 2.9 / distance) * (1 - clamp((age - attack) / 0.145))
  const tailX = headX - dx * trail / 2
  const tailY = headY - dy * trail / 2
  const length = trail * distance
  const a = direction + pi / 2
  const swipe = stage.brush('swipe', tone)
  const halo = stage.brush('halo', tone)
  stage.draw(halo, tailX, tailY, length * 1.35, amount * 0.91, direction, alpha * 0.44, true)
  if (tone === 'thunder') {
    const bolt = stage.brush('bolt', 'thunder', Math.floor(age * 22) % 4)
    stage.draw(bolt, tailX, tailY, length, amount * 0.88, direction, alpha, true)
  } else {
    stage.draw(stage.brush('ink'), tailX, tailY, length, amount * 0.28, direction, alpha * 0.72)
    stage.draw(swipe, tailX, tailY, length, amount * 0.14, direction, alpha, true)
    stage.draw(swipe, tailX, tailY, length * 0.9, -amount * 0.26, direction + 0.045, alpha * 0.62, true)
  }
  if (tone === 'fire') {
    const rnd = randomStream(seed + 957)
    for (let i = 0; i < 15; ++i) {
      const step = (rnd() + age * 3) % 1
      const offset = amount * (rnd() - 0.5) * 0.52
      stage.draw(stage.brush('ember', 'fire', i % 3), headX - dx * trail * step + Math.cos(a) * offset,
        headY - dy * trail * step + Math.sin(a) * offset, amount * 0.56, amount * (0.98 - 0.39 * step),
        a + (rnd() - 0.5) * 0.6 + pi, alpha * (1 - step), true)
    }
  }
  const rand = randomStream(seed + 801)
  const spark = stage.brush('spark', tone)
  for (let i = 0; i < 24; ++i) {
    const t = (rand() + age * 2.6) % 1
    const offset = (rand() - 0.5) * amount * (0.35 + t * 0.55)
    stage.draw(spark, headX - dx * trail * t + Math.cos(a) * offset, headY - dy * trail * t + Math.sin(a) * offset,
      amount * (0.035 + rand() * 0.2), amount * 0.023, direction, alpha * (1 - t), true)
  }
  stage.draw(stage.brush('ink'), headX, headY, amount * 1.14, amount * 0.54, a, alpha * 0.94)
  stage.draw(halo, headX, headY, amount * 1.4, amount * 0.68, a, alpha * 0.7, true)
  stage.draw(swipe, headX, headY, amount, amount * 0.47, a, alpha)
  stage.draw(swipe, headX, headY, amount, amount * 0.47, a, alpha * 0.82, true)
  stage.draw(stage.brush('star', tone), headX, headY, amount * 0.89, amount * 0.77, a + 0.4, alpha * 0.76, true)
}

function dodge(layout: Layout, cue: BattleCue, p: number) {
  const { stage, anchors, size } = layout
  const seat = layout.seat(cue.sourceSeat)
  const direction = seat.x > stage.width / 2 ? -1 : 1
  const ease = Math.sin(out(p / 1.35) * pi)
  const step = direction * size * 0.27 * ease
  const actor = stage.image(anchors.portrait(cue.sourceSeat))
  layout.shift(cue.sourceSeat, step, -size * 0.048 * ease)
  if (actor) {
    const afterimage = cutIn(stage, actor)
    for (const i of [1, 2]) {
      stage.draw(afterimage, seat.x - i * step * 0.58, seat.y, seat.w * 1.3, seat.h, -0.06 * i * direction,
        (0.35 - i * 0.08) * pulse(p), true)
    }
  }
  const sweep = stage.brush('swipe', 'ice')
  for (let i = 0; i < 3; ++i) {
    const t = (p - 0.064 * i) / 0.79
    const a = size * 1.64 * (0.47 + 0.53 * out(t * 3))
    const xx = seat.x + (out(t) - 0.5) * size * direction * 0.73
    const yy = seat.y - size * (i - 1) * 0.22
    stage.draw(sweep, xx, yy, direction * a, a * (0.36 - 0.08 * i), direction * (-0.19 - 0.36 * t),
      pulse(t), true)
  }
  particles(stage, 'ice', seat.x, seat.y, size, p, cue.sequence, 25)
}

function shock(stage: Stage, tone: Tone, x: number, y: number, size: number, p: number, seed: number) {
  const life = pulse(p / 0.68, 0.16, 0.78)
  if (life <= 0) return
  const expand = out(p * 2.3)
  const width = size * (0.54 + expand * 2.84)
  const ground = y + size * (0.19 + 0.18 * expand)
  const wave = stage.brush('wave', tone)
  const ink = stage.brush('ink')
  stage.draw(ink, x, ground, width * 0.89, width * 0.36, -0.09, life * 0.9)
  stage.draw(wave, x, ground, width, width * 0.25, -0.09, life, true)
  const rand = randomStream(seed * 7 + 139)
  for (let i = 0; i < 16; i++) {
    const a = 2 * pi * rand()
    const r = width * (rand() * 0.18 + 0.28)
    const dx = r * Math.cos(a)
    const dy = r * Math.sin(a) * 0.48
    const length = (rand() * 0.36 + 0.15) * size * (1 - p)
    const alpha = life * rand()
    stage.draw(ink, x + dx, y + dy, length, length * 0.4, Math.atan2(dy, dx), alpha)
    stage.draw(stage.brush('spark', tone), x + dx, y + dy, length * 2, length * 0.09, Math.atan2(dy, dx), life, true)
  }
}

function burst(layout: Layout, cue: BattleCue, seat: number, p: number) {
  const { stage, size } = layout
  const { x, y } = layout.seat(seat)
  const tone = cue.nature === 'Normal' ? 'blood' : element(cue)
  const flash = pulse(p / 0.52, 0.14, 0.8)
  const push = size * (0.88 + 1.72 * out(p * 2.8))
  const shake = (1 - clamp(p * 3)) ** 2 * size * 0.083
  layout.shift(seat, Math.sin(p * 86) * shake, Math.sin(p * 47) * shake * 0.56)
  if (tone === 'thunder' || tone === 'fire') shock(stage, tone, x, y, size, p, cue.sequence)
  stage.draw(stage.brush('halo', tone), x, y, push, push, 0, flash * 0.94, true)
  if (tone === 'thunder') {
    const height = Math.max(size * 1.7, y)
    const phase = Math.floor(p * 24) % 4
    const alpha = pulse(p / 0.53) * (phase === 2 ? 0.54 : 1)
    stage.draw(stage.brush('halo', 'thunder'), x, y - height / 2, size * 1.46, height * 1.56, 0, alpha * 0.78, true)
    for (const side of [-1, 1]) {
      const reach = size * (0.35 + out(p * 2.1) * 1.06)
      const drop = size * (0.38 - 0.12 * side)
      const discharge = stage.brush('bolt', tone, (4 + phase + side) % 4)
      stage.draw(discharge, x + side * reach / 2, y + drop / 2, Math.hypot(reach, drop),
        size * 0.72, Math.atan2(drop, side * reach), pulse(p / 0.65, 0.18, 0.65), true)
    }
    for (let i = 0; i < 3; ++i) {
      const dx = size * (i - 1) * 0.61
      stage.draw(stage.brush('bolt', 'thunder', (phase + i) % 4), x + dx / 2, y - height / 2, Math.hypot(dx, height) * 1.06,
        Math.min(size * 1.74, height * 0.51), Math.atan2(height, -dx), alpha * (i === 1 ? 1 : 0.53), true)
    }
  } else if (tone === 'fire') {
    const rand = randomStream(cue.sequence + 713)
    for (let i = 0; i < 18; ++i) {
      const a = rand() * pi * 2
      const t = p * 1.3 - rand() * 0.27
      const dx = size * (0.08 + rand() * 0.61) * out(t * 3)
      const h = size * (1.1 + rand() * 1.05) * (1 - t)
      stage.draw(stage.brush('ember', 'fire', i % 3), x + Math.cos(a) * dx, y + Math.sin(a) * dx * 0.61 - size * t * 0.72,
        h * (i % 2 ? -0.62 : 0.62), h, 0.66 * Math.cos(a) + 0.33 * Math.sin(14 * t + i), pulse(t, 0.08, 0.65) * 0.67, true)
    }
  } else {
    const w = size * (1.3 + 0.84 * out(p * 4))
    stage.draw(stage.brush('ink'), x, y, w, w * 0.39, -0.61, flash * 0.96)
    stage.draw(stage.brush('swipe', tone), x, y, w, w * 0.29, -0.61, flash, true)
    stage.draw(stage.brush('swipe'), x, y, w, w * 0.095, -0.65, flash, true)
  }
  stage.draw(stage.brush('star', tone), x, y, size * 2.84, size * 1.26, -0.23, flash * 0.82, true)
  particles(stage, tone, x, y, size * 1.36, p, cue.sequence, 55)
}

function skill(layout: Layout, cue: BattleCue, p: number) {
  const { stage, center, anchors } = layout
  const actor = stage.image(anchors.portrait(cue.sourceSeat))
  const w = Math.min(stage.width * 0.88, stage.height * 1.82, 900)
  const h = w * 0.32
  const x = stage.width / 2
  const y = Math.min(stage.height - h * 0.82, Math.max(center.y - 0.16 * h, h * 0.82))
  const alpha = pulse(p, 0.11, 0.23)
  const enter = out(p * 4)
  const exit = clamp((p - 0.78) / 0.22) ** 2
  const offset = (1 - enter - exit) * w * 0.39
  const s = w * (0.65 + 0.35 * enter)
  const ink = stage.brush('ink')
  const swipe = stage.brush('swipe')
  stage.draw(ink, x - offset, y, s * 1.34, h * 2.24, -0.06, alpha)
  stage.draw(ink, x - offset, y, s * 1.37, -h * 1.84, -0.09, alpha)
  stage.draw(swipe, x - offset, y + h * 0.45, s * 1.1, h * 0.28, -0.1, alpha * 0.9, true)
  stage.draw(swipe, x + offset, y - h * 0.33, -s * 1.04, -h * 0.34, -0.1, alpha * 0.78, true)
  if (actor) {
    const zoom = 1 + p * 0.08
    stage.draw(cutIn(stage, actor), x - w * 0.207 - offset, y, w * 0.54 * zoom, h * 1.33 * zoom, -0.02, alpha)
  }
  const tx = x + (actor ? w * 0.176 : 0) + offset
  const reveal = pulse((p - 0.065) / 0.935, 0.11, 0.26)
  const scale = 1 + 0.6 * (1 - out((p - 0.065) * 5)) + exit * 0.1
  stage.draw(titleInk(stage, cue.label, cue.actorName), tx, y, w * 0.49 * scale, h * 0.71 * scale, -0.035, reveal)
  stage.draw(stage.brush('star'), tx - w * 0.18 + w * p * 0.43, y - h * 0.32, h, h * 0.47, -0.12, pulse(p / 0.66) * 0.74, true)
  particles(stage, 'gold', x, y, w * 0.57, p, cue.sequence, 44)
}

function heal(layout: Layout, seat: number, p: number, seed: number) {
  const { stage, size } = layout
  const { x, y } = layout.seat(seat)
  const a = pulse(p, 0.12, 0.68)
  stage.draw(stage.brush('halo', 'jade'), x, y, size * 1.9, size * 2.34, 0, a, true)
  for (let i = 0; i < 3; ++i) {
    const t = clamp(p * 1.34 - i * 0.12)
    const yy = y + size * (0.48 - t)
    const w = size * (1.38 + Math.sin(pi * t) * 0.32)
    stage.draw(stage.brush('swipe', 'jade'), x, yy, w, -size * 0.76, 0.31 * Math.sin((t - i) * 5), pulse(t) * 0.74, true)
  }
  particles(stage, 'jade', x, y, size, p, seed, 37)
}

function result(layout: Layout, cue: BattleCue, seat: number, p: number) {
  const { stage, size } = layout
  const target = layout.seat(seat)
  const positive = cue.kind === 'Recovery' || cue.kind === 'Rescued'
  const text = cue.kind === 'Rescued' ? '脱险' : cue.kind === 'Dying' ? '濒危'
    : (positive ? '+' : '−') + Math.abs(cue.hpDelta || 1)
  const t = clamp((p - 0.03) / 0.97)
  const w = size * (0.81 + 0.29 * Math.sin(clamp(t * 3.6) * pi)) * out(t * 7)
  const x = Math.max(w / 2, Math.min(stage.width - w / 2, target.x + 0.13 * size))
  const y = Math.max(w * 0.4, target.y - (0.06 + 0.52 * out(t)) * size)
  stage.draw(amountInk(stage, text, positive), x, y, w, w * 0.71, 0, pulse(t))
}

function dissipate(layout: Layout, seat: number, p: number, seed: number) {
  const { stage, size } = layout
  const { x, y } = layout.seat(seat)
  const rand = randomStream(seed + 92)
  const debris = stage.brush('shard')
  stage.draw(stage.brush('ink'), x, y, size * 2, size * 1.58, -0.84, pulse(p, 0.16, 0.68))
  for (let i = 0; i < 39; ++i) {
    const xx = x + (rand() - 0.46) * size * (0.85 + p)
    const yy = y + (rand() - 0.4 - rand() * 1.36 * p) * size
    const w = size * (0.26 - rand() * 0.2) * (1 - p)
    stage.draw(debris, xx, yy, w, w * 0.91, p * 8 + rand() * 6, pulse(p))
  }
  particles(stage, 'gold', x, y, size * 1.13, p, seed, 26)
}

function drawCards(layout: Layout, seat: number, cue: BattleCue, p: number) {
  if (p <= 0 || p >= 1 || cue.drawCount === 0) return
  const { stage, size, center } = layout
  const target = layout.receive(seat)
  // Stagger the backs and land the last one before the hand updates.
  // Even when drawing for the viewer we only know a public count.
  const back = stage.back()
  const count = Math.min(4, cue.drawCount ?? 1)
  const angle = Math.atan2(target.y - center.y, target.x - center.x)
  const stagger = .13
  for (let i = 0; i < count; ++i) {
    const t = (p - stagger * i) / (1 - stagger * (count - 1))
    if (t <= 0 || t >= 1) continue
    const flight = (1 - Math.cos(pi * t)) / 2
    const arc = Math.sin(t * pi)
    const spread = (i - (count - 1) / 2) * arc
    const x = mix(center.x, target.x, flight) - size * Math.sin(angle) * spread * .37
    const y = mix(center.y, target.y, flight) - size * arc * .38 + size * Math.cos(angle) * spread * .37
    const w = size * (.34 + arc * .21)
    const alpha = pulse(t, .12, .19)
    stage.draw(stage.brush('swipe'), x, y, size * 1.44, size * .18, angle, alpha, true)
    stage.draw(back, x, y, w, w * 1.4, .34 * spread + (1 - t) * .29, alpha)
    stage.draw(stage.brush('star'), x + w * .39, y - w * .61, w * .82, w * .5, -.23, alpha, true)
  }
  stage.draw(stage.brush('halo'), target.x, target.y, size * 1.54, size * 1.4, 0, pulse((p - .55) / .45) * .56, true)
}

function judgmentSpot(layout: Layout, seat: number) {
  const { anchors, size, host } = layout
  // The viewer's delayed tricks sit above the hand, the others' below
  // their portrait. Avoid covering the portrait with the moving card.
  if (seat === anchors.getViewerSeat?.()) {
    const hand = anchors.getHand()?.getBoundingClientRect()
    if (hand?.width) return { x: hand.left - host.left + .15 * size, y: hand.top - host.top - .12 * size }
  }
  const spot = layout.seat(seat)
  return { x: spot.x + spot.w * .4, y: spot.y + spot.h * .47 }
}

function transferLightning(layout: Layout, cue: BattleCue, p: number) {
  const next = cue.targetSeats?.[0]
  if (next == null || next < 0 || cue.sourceSeat < 0 || next === cue.sourceSeat || p <= 0 || p >= 1) return
  const { stage, size, anchors } = layout
  const start = judgmentSpot(layout, cue.sourceSeat)
  const end = judgmentSpot(layout, next)
  const dx = end.x - start.x
  const dy = end.y - start.y
  const distance = Math.hypot(dx, dy)
  if (distance < 1) return
  // Bend into the play area, even when two neighbours are across the top.
  const side = dx * (stage.height / 2 - start.y) - dy * (stage.width / 2 - start.x) < 0 ? -1 : 1
  // On the right edge the marks are outside both portraits. Allow enough
  // room to go around the second portrait before dropping into its slot.
  const outside = Math.min(start.x, end.x) > stage.width * .75
  const bend = side * (outside ? Math.min(size * 1.53 / distance, .86) : Math.min(size * .58 / distance, .25))
  const k = p * p * (3 - 2 * p)
  const arc = 4 * k * (1 - k)
  const x = start.x + dx * k - dy * bend * arc
  const y = start.y + dy * k + dx * bend * arc
  const w = size * (.18 + arc * .32)
  const slope = bend * (4 - 8 * k)
  const a = Math.atan2(dy + dx * slope, dx - dy * slope)
  const alpha = pulse(p, .12, .16)
  const tail = w * arc * 1.7
  const glow = stage.brush('halo', 'thunder')
  // The light stays with the travelling delayed trick. Only actual
  // thunder damage can trigger a downward bolt or a hit reaction.
  stage.draw(glow, x, y, w * 2.1, w * 2.5, 0, alpha * .74, true)
  stage.draw(stage.brush('swipe', 'thunder'), x - tail * Math.cos(a) * .5, y - tail * Math.sin(a) * .5,
    tail, w * .38, a, alpha, true)
  stage.draw(flyingCard(stage, cue, anchors.cardArt), x, y, w, w * 1.4, .19 * Math.sin(p * pi * 2), alpha)
}

// The card leaves its owner, not the character who cast the trick. A hidden
// slot is represented by the common back for the whole journey.
function moveCard(layout: Layout, beat: Beat, time: number, origin?: Spot) {
  const { cue } = beat
  const { stage, anchors, center, size } = layout
  const take = cue.kind === 'CardTransfer'
  const start = origin ? layout.absolute(origin) : layout.seat(cue.sourceSeat)
  const dest = take ? layout.receive(cue.targetSeats[0]) : { x: center.x + size * 0.8, y: center.y }
  const t = clamp((time - beat.start) / (beat.impact - beat.start))
  const after = clamp((time - beat.impact) / (beat.end - beat.impact))
  const k = t * t * (3 - 2 * t)
  const arc = Math.sin(pi * k)
  const dir = dest.x >= start.x ? 1 : -1
  const x = mix(start.x, dest.x, k) + dir * size * 0.19 * arc
  const y = mix(start.y, dest.y, k) - size * 0.35 * arc
  const w = size * (0.27 + 0.32 * arc + (take ? 0.06 : 0.3) * k)
  const angle = Math.atan2(dest.y - start.y, dest.x - start.x)
  const tone = take ? 'gold' : 'fire'
  const alpha = clamp(t * 7) * (1 - (take ? clamp((t - 0.82) / 0.18) : out(after)))
  if (alpha > 0) {
    const art = cue.originZone !== 'Hand' && cue.publicCard
      ? flyingCard(stage, cue, anchors.cardArt) : stage.back()
    stage.draw(stage.brush('halo', tone), x, y, w * 2.2, w * 2.6, 0, alpha * 0.65, true)
    stage.draw(stage.brush('swipe', tone), x, y, w * 2.9, w * 0.44, angle, alpha * arc * 0.7, true)
    stage.face(art, x, y, w, dir * (0.26 * arc + (take ? 0 : 0.1 * k)), dir * 0.64 * arc, alpha)
    stage.draw(stage.brush('star', tone), x + w * 0.41, y - w * 0.6, w, w * 0.55, 0, arc * alpha, true)
  }
  const strike = pulse((t - 0.85 + after * 0.4) / 0.55, 0.3, 0.68)
  if (strike <= 0) return
  if (!take) {
    stage.draw(stage.brush('ink'), dest.x, dest.y, size * 1.15, size * 0.4, -0.72, strike)
    stage.draw(stage.brush('swipe', 'blood'), dest.x, dest.y, size * 1.29, size * 0.22, -0.72, strike, true)
  }
  stage.draw(stage.brush('halo', tone), dest.x, dest.y, size * 1.4, size * 0.86, 0, strike * 0.68, true)
  particles(stage, tone, dest.x, dest.y, size * 0.84, after, cue.sequence, 15)
}

export function paint(layout: Layout, beat: Beat, time: number, origin?: Spot) {
  const { cue } = beat
  const age = time - beat.start
  const p = clamp(age / (beat.end - beat.start))
  const { stage, size } = layout
  const targets = cue.targetSeats?.length ? cue.targetSeats : [cue.sourceSeat]
  const tone = element(cue)
  const owner = layout.seat(cue.originSeat ?? cue.sourceSeat)

  switch (cue.kind) {
    case 'PublicReveal':
      if (!cue.harvest && cue.cardKind && cue.sourceSeat >= 0)
        deal(layout, cue, age, beat.impact - beat.start, origin)
      break
    case 'LightningTransfer':
      transferLightning(layout, cue, age / Math.max(.001, beat.impact - beat.start))
      break
    case 'CardTransfer':
    case 'CardRemoved':
    case 'CardDiscard':
      if (targetMove(cue)) moveCard(layout, beat, time, origin)
      break
    case 'Judgment': judgment(layout, cue, p); break
    case 'Card':
    case 'Response': {
      const landing = deal(layout, cue, age, beat.impact - beat.start, origin)
      if (trick(layout, cue, p, landing)) break
      if (cue.cardKind === 'Dodge') dodge(layout, cue, p)
      else if (cue.kind === 'Card') {
        for (const seat of targets) {
          const target = layout.seat(seat)
          if (isSlash(cue.cardKind))
            blade(layout, owner, target, age - bladeTiming.start, tone, cue.sequence)
          else stage.draw(stage.brush('halo', tone), target.x, target.y, size * 1.74, size * 1.74, 0, pulse(p) * 0.44, true)
        }
      }
      break
    }
    case 'ChainPropagation':
      for (const seat of targets) blade(layout, owner, layout.seat(seat), age, tone, cue.sequence, true)
      break
    case 'Stage':
      shock(stage, 'fire', owner.x, owner.y, size, p, cue.sequence)
      if (p > 0.17) skill(layout, { ...cue, label: cue.targetNames?.[0] ?? '转阵', actorName: '第二阶段' }, (p - 0.17) / 0.83)
      break
    case 'Skill':
    case 'Weapon': skill(layout, cue, p); break
    case 'Death':
      for (const seat of targets) dissipate(layout, seat, p, cue.sequence)
      break
    case 'Turn':
      stage.draw(stage.brush('halo'), owner.x, owner.y, size * 1.82, size * 1.95, 0, pulse(p) * 0.41, true)
      break
    case 'Draw':
      for (const seat of targets) drawCards(layout, seat, cue, age / Math.max(.001, beat.impact - beat.start))
      break
    case 'HpLoss':
    case 'Damage':
    case 'Rescued':
    case 'Dying':
    case 'Recovery':
      for (const seat of targets) {
        if (cue.kind === 'Damage' && time >= beat.impact)
          burst(layout, cue, seat, (time - beat.impact) / (beat.end - beat.impact))
        if (cue.kind === 'Recovery' || cue.kind === 'Rescued') heal(layout, seat, p, cue.sequence)
        if (time >= beat.impact) result(layout, cue, seat, p)
      }
      break
  }
}
