import type { BattleCue } from '../game/protocol'
import { flyingCard } from './inscriptions'
import type { Layout, Spot } from './layout'
import { mix, out, particles, pi, pulse } from './motion'
import { arrow, banner, dust, emblem, judgeSeal, link, petal } from './ornaments'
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

function fireAttack(layout: Layout, target: Spot, p: number, seed: number) {
  const { stage, size, center } = layout
  const t = out(p / 0.55)
  const x = mix(center.x, target.x, t)
  const y = mix(center.y, target.y, t) + size * (0.29 - Math.sin(pi * t) * 0.7)
  const w = size * (0.26 + 1.76 * t)
  const life = pulse(p, 0.16, 0.38)
  stage.draw(stage.brush('ink'), x, y, w * 0.94, w * 0.38, -0.08, life)
  stage.draw(stage.brush('wave', 'fire'), x, y, w, w * 0.37, -0.08, life, true)
  const rand = randomStream(seed + 441)
  for (let i = 0; i < 22; ++i) {
    const a = i * 2.4 + 6 * p
    const offset = (p * 1.71 + rand()) % 1
    const radius = w * (0.29 + 0.08 * rand())
    const xx = x + radius * Math.cos(a)
    const yy = y + radius * Math.sin(a) * 0.28 - offset * offset * w * 0.59
    const h = w * (0.25 + 0.64 * rand()) * (1 - offset * 0.64)
    stage.draw(stage.brush('ember', 'fire', i % 3), xx, yy - 0.24 * h, 0.58 * h, h,
      Math.sin(a) * 0.46, life * pulse(offset, 0.07, 0.68), true)
    stage.draw(stage.brush('spark', 'fire'), xx + size * 0.12 * Math.sin(a * 2), yy - size * offset * 0.72,
      0.18 * h, 0.04 * h, pi * 0.54, life * pulse(offset), true)
  }
}

function garden(layout: Layout, targets: Spot[], p: number, seed: number) {
  const { stage, size, center } = layout
  const rand = randomStream(seed + 532)
  const bloom = stage.texture('peach-flower', petal)
  const breeze = stage.brush('swipe', 'jade')
  for (const target of [center, ...targets]) {
    const phase = rand() * pi * 2
    const wind = size * Math.sin(p * pi * 2 + phase) * 0.38
    stage.draw(breeze, target.x - wind, target.y + size * (0.54 - p), size * (1.22 + 0.58 * rand()), -size * 0.76,
      0.54 * Math.sin(p * 4 + phase), pulse(p) * 0.49, true)
    for (let i = 0; i < 13; ++i) {
      const t = (p - rand() * 0.21) / (0.55 + rand() * 0.24)
      const a = rand() * pi * 2
      const w = size * (0.081 + 0.126 * rand())
      const x = target.x + size * (0.8 * Math.cos(a) + Math.sin(a + t * pi) * 0.47) + wind
      const y = target.y + size * (t * 1.88 - 0.97 + 0.14 * Math.sin(a + t * 6))
      stage.draw(bloom, x, y, w, w * 0.74 * Math.sin(a + t * 9), a + t * 3, pulse(t))
    }
  }
}

// A shield rises over the contested card. An elephant charge fans out to the
// declared targets. Neither visual asserts which players will be affected.
function sigil(layout: Layout, cue: BattleCue, targets: Spot[], p: number, cold: boolean) {
  const { stage, size, center, anchors } = layout
  const tone = cold ? 'ice' : 'gold'
  const alpha = pulse(p, 0.19, 0.3)
  const scale = size * (0.71 + (cold ? 1.46 : 1.17) * out(p * 2))
  const x = center.x
  const y = center.y - size * 0.11
  const ink = stage.brush('ink')
  const stroke = stage.brush('swipe', tone)
  if (!cold) {
    const flag = stage.texture('pennant', banner)
    for (const side of [-1, 1]) {
      const wave = 0.12 * Math.sin(12 * p + side)
      stage.draw(flag, x + side * scale * 0.56, y - scale * 0.04, scale * (0.44 + wave * 0.38),
        scale * 0.86, side * 0.3 + wave, alpha)
    }
  }
  for (let i = 0; i < 5; i++) {
    const a = pi * 0.4 * i + p * (cold ? 2 : -0.81)
    const dx = Math.sin(a) * scale
    const dy = Math.cos(a) * scale
    stage.draw(ink, x + dx * 0.18, y - dy * 0.18, scale * 0.94, scale * 0.69, a, alpha)
    if (cold) stage.draw(stroke, x + dx * 0.32, y - dy * 0.32, scale * 0.85, scale * 0.32, a, alpha, true)
  }
  const image = stage.image(anchors.cardArt(cold ? 'Nullification' : 'BarbarianAssault'))
  if (image) stage.draw(emblem(stage, image, cold), x, y, scale * 0.85, scale * 0.74, 0, alpha)
  stage.draw(stage.brush('wave', tone), x, y, scale * 1.21, scale * 1.17, p * 0.42, alpha, true)
  particles(stage, tone, x, y, scale * 0.94, p, cue.sequence)
  if (!cold) {
    const cloud = stage.texture('dust', dust)
    for (const [i, target] of targets.entries()) {
      const t = (p - 0.18 - 0.04 * (i % 3)) / 0.72
      const k = out(t * 1.2)
      const xx = mix(x, target.x, k)
      const yy = mix(y, target.y + size * 0.25, k) - size * out(t - 0.63) * 0.24
      const life = pulse(t)
      const width = size * (0.32 + 1.47 * k)
      const angle = 0.19 * Math.sin(i * 7 + 3 * t)
      stage.draw(ink, xx, yy + width * 0.09, width * 0.89, width * 0.3, angle, life * 0.76)
      stage.draw(cloud, xx, yy, i % 2 ? width : -width, width * (0.39 + 0.24 * clamp(t)), angle, life)
      particles(stage, 'gold', xx, yy, width * 0.53, t, cue.sequence + i, 14)
    }
  }
}

export function judgment(layout: Layout, cue: BattleCue, p: number) {
  if (!cue.publicCard || p >= 0.87) return
  const { stage, size, center, anchors } = layout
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

export function trick(layout: Layout, cue: BattleCue, progress: number) {
  const p = (progress - 0.16) / 0.84
  // Recasting a chain has no targets. Never invent a self-target in this case.
  const targets = (cue.targetSeats ?? []).map(id => layout.seat(id))
  switch (cue.cardKind) {
    case 'ArrowBarrage': barrage(layout, layout.seat(cue.sourceSeat), targets, p, cue.sequence); break
    case 'IronChain':
      if (targets.length === 1) tether(layout, layout.center, targets[0], p)
      else for (let i = 1; i < targets.length; i++) tether(layout, targets[i - 1], targets[i], p)
      break
    case 'FireAttack': for (const target of targets) fireAttack(layout, target, p, cue.sequence); break
    case 'PeachGarden': garden(layout, targets, p, cue.sequence); break
    case 'Nullification': sigil(layout, cue, targets, p, true); break
    case 'BarbarianAssault': sigil(layout, cue, targets, p, false); break
    default: return false
  }
  return true
}
