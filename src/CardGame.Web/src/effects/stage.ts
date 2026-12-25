// Pixi's CSP compatibility module replaces runtime code generation.
import 'pixi.js/unsafe-eval'
import { CanvasRenderer, CanvasSource, Container, PerspectiveMesh, Sprite, Texture, WebGLRenderer } from 'pixi.js'
import { clamp } from './timeline'
import { pigment, type Pigment, type Tone } from './textures'
import { arrow, banner, cardBack, dust, judgeSeal, link, petal } from './ornaments'
import { duelSword, warShield, wardArc } from './trickArt'
import backUrl from './zhu-lu-back.webp'

const init = { width: 1, height: 1, backgroundAlpha: 0, skipExtensionImports: true }

/** Pixi owns GPU textures and draw calls, but never decides when the game advances. */
export class Stage {
  private root = new Container()
  private readonly pool: Sprite[] = []
  private card?: PerspectiveMesh
  private readonly textures = new Map<string, Texture>()
  private readonly images = new Map<string, HTMLImageElement>()
  private count = 0
  width = 0
  height = 0
  private density = 0
  private disposed = false
  private warmup?: number
  private readonly pending: (() => Texture)[] = []

  static async create(host: HTMLElement) {
    // Use the real surface for detection. Creating and immediately losing a
    // second WebGL context can stall the first live turn on a cold driver.
    try {
      const canvas = document.createElement('canvas')
      canvas.width = canvas.height = 1
      const attributes: WebGLContextAttributes = { stencil: true, antialias: false }
      const context = canvas.getContext('webgl2', attributes) ?? canvas.getContext('webgl', attributes)
      if (context?.getContextAttributes()?.stencil) {
        const renderer = new WebGLRenderer()
        await renderer.init({ ...init, canvas })
        return new Stage(host, renderer)
      }
    } catch { /* Canvas rendering remains available without a working driver. */ }
    const renderer = new CanvasRenderer()
    await renderer.init(init)
    return new Stage(host, renderer)
  }

  private constructor(private readonly host: HTMLElement, private renderer: WebGLRenderer | CanvasRenderer) {
    // Compile the sprite pipeline while the surface is still detached and 1×1.
    // The first visible card should not have to absorb driver initialization.
    this.draw(this.brush('halo'), -2, -2, 1, 1, 0, 1, true)
    this.face(this.brush('halo'), -2, -2, 1, 0, 0, 1)
    this.end()
    this.attach()
    const brushes: [Pigment, Tone?, number?][] = [
      ['ink'], ['swipe'], ['swipe', 'fire'], ['ember', 'fire'], ['ember', 'fire', 1], ['ember', 'fire', 2],
      ['swipe', 'thunder'], ['swipe', 'ice'], ['swipe', 'blood'], ['swipe', 'jade'],
      ['wave', 'fire'], ['wave', 'thunder'], ['wave', 'gold'], ['wave', 'ice'], ['wave', 'blood'], ['wave','jade'],
      ['bolt','thunder',0], ['bolt','thunder',1], ['bolt','thunder',2], ['bolt','thunder',3],
    ]
    for (const brush of brushes) this.prepare(() => this.brush(...brush))
    this.image(backUrl)
    this.prepare(() => this.back())
    for (const [id, build] of Object.entries({
      arrow, pennant:banner, dust, duelSword, warShield, wardArc, judgment:judgeSeal, 'peach-flower':petal,
      link: () => link(false), 'link-near': () => link(true),
    })) this.prepare(() => this.texture(id,build))
  }

  // Spread both rasterization and the first GPU upload across idle frames.
  // This queue is optional. The render path can still request any cold texture.
  prepare(create: () => Texture) {
    if (this.disposed || typeof requestIdleCallback !== 'function') return
    this.pending.push(create)
    if (this.warmup === undefined) this.warmup = requestIdleCallback(this.prepareOne)
  }

  private readonly prepareOne = (deadline: IdleDeadline) => {
    this.warmup = undefined
    if (this.disposed) return
    if (deadline.timeRemaining() >= 4) {
      const texture = this.pending.shift()?.()
      if (texture && this.renderer instanceof WebGLRenderer && !this.renderer.gl.isContextLost())
        this.renderer.texture.initSource(texture.source)
    }
    if (this.pending.length) this.warmup = requestIdleCallback(this.prepareOne)
  }

  private attach() {
    const { host, renderer } = this
    const canvas = renderer.canvas
    canvas.dataset.fxRenderer = renderer.name
    canvas.setAttribute('aria-hidden', 'true')
    Object.assign(canvas.style, { position: 'absolute', inset: '0', width: '100%', height: '100%', pointerEvents: 'none' })
    host.appendChild(canvas)
    if (renderer instanceof WebGLRenderer)
      canvas.addEventListener('webglcontextlost', this.fallback, { once: true })
  }

  // A lost device must not drop cues or freeze a decision behind the presentation.
  // Rebind the existing texture sources to a new canvas, leaving the clock untouched.
  private readonly fallback = async () => {
    const replacement = new CanvasRenderer()
    await replacement.init(init)
    if (this.disposed) {
      replacement.destroy()
      return
    }
    this.detach()
    this.renderer = replacement
    this.root = new Container()
    this.card = undefined
    this.pool.length = 0
    this.density = 0
    this.attach()
    this.onLoad?.()
  }

  onLoad?: () => void

  image(url?: string) {
    if (!url) return
    let image = this.images.get(url)
    if (!image) {
      image = new Image()
      image.decoding = 'async'
      image.onload = () => this.onLoad?.()
      image.src = url
      if (this.images.size >= 48) this.images.delete(this.images.keys().next().value!)
      this.images.set(url, image)
    }
    return image.complete && image.naturalWidth > 0 ? image : undefined
  }

  texture(key: string, create: () => HTMLCanvasElement) {
    let texture = this.textures.get(key)
    if (texture) this.textures.delete(key)
    else texture = new Texture({ source: new CanvasSource({ resource: create(), resolution: 1 }) })
    this.textures.set(key, texture)
    return texture
  }

  brush(kind: Pigment, tone: Tone = 'gold', phase = 0) {
    return this.texture(`${kind}:${tone}:${phase}`, () => pigment(kind, tone, phase))
  }

  back() {
    const art = this.image(backUrl)
    return this.texture(art ? 'cardBack' : 'pendingBack', () => cardBack(art))
  }

  begin() {
    this.count = 0
    if (this.card) this.card.visible = false
    const w = Math.max(1, this.host.clientWidth)
    const h = Math.max(1, this.host.clientHeight)
    // The full-screen transparent layer is cleared and composited on each
    // painted frame. Leave the DOM cards and text at native resolution.
    const pixels = this.renderer instanceof WebGLRenderer ? 2_304_000 : 1_600_000
    const density = Math.min(devicePixelRatio || 1, 2, Math.sqrt(pixels / (w * h)))
    if (w === this.width && h === this.height && density === this.density) return
    this.width = w
    this.height = h
    this.density = density
    this.renderer.resize(w, h, density)
  }

  draw(texture: Texture, x: number, y: number, width: number, height: number, angle: number, alpha: number, add = false) {
    if (alpha < 0.01 || !width || !height) return
    let sprite = this.pool[this.count++]
    if (!sprite) {
      sprite = this.root.addChild(new Sprite({ anchor: 0.5 }))
      this.pool.push(sprite)
    }
    sprite.texture = texture
    sprite.position.set(x, y)
    sprite.scale.set(width / texture.width, height / texture.height)
    sprite.rotation = angle
    sprite.alpha = clamp(alpha)
    sprite.blendMode = add ? 'add' : 'normal'
    sprite.visible = true
  }

  // A flight always lands before the next face is revealed. Reuse one sheet
  // and project all four corners around its centre, including foreshortening.
  face(texture: Texture, x: number, y: number, w: number, roll: number, tilt: number, alpha: number) {
    if (alpha < 0.01 || w < 1) return
    if (this.renderer instanceof CanvasRenderer) {
      this.draw(texture, x, y, w * Math.cos(tilt), w * 1.4, roll, alpha)
      return
    }
    const card = this.card ??= this.root.addChild(new PerspectiveMesh({ texture, verticesX: 7, verticesY: 9 }))
    card.texture = texture
    card.visible = true
    card.alpha = alpha
    this.root.setChildIndex(card, this.count)
    const pitch = Math.abs(tilt) * 0.62
    const corner = (u: number, v: number): [number, number] => {
      const depth = -Math.sin(tilt) * u
      const z = depth * Math.cos(pitch) + v * Math.sin(pitch)
      const scale = w * 3.2 / (3.2 - z)
      return [scale * u * Math.cos(tilt), scale * (v * Math.cos(pitch) - depth * Math.sin(pitch))]
    }
    card.setCorners(...corner(-0.5, -0.7), ...corner(0.5, -0.7), ...corner(0.5, 0.7), ...corner(-0.5, 0.7))
    card.position.set(x, y)
    card.rotation = roll
  }

  end() {
    for (let i = this.count; i < this.pool.length && this.pool[i].visible; i++) {
      this.pool[i].visible = false
      this.pool[i].texture = Texture.EMPTY
    }
    if (!(this.renderer instanceof WebGLRenderer) || !this.renderer.gl.isContextLost())
      this.renderer.render(this.root)
    // Only cold textures retire. A busy frame cannot evict its own active sprites.
    const limit = Math.max(72, this.count + (this.card?.visible ? 1 : 0))
    while (this.textures.size > limit) {
      const [key, texture] = this.textures.entries().next().value!
      this.textures.delete(key)
      texture.destroy(true)
    }
  }

  private detach() {
    this.renderer.canvas.removeEventListener('webglcontextlost', this.fallback)
    this.root.destroy({ children: true })
    this.renderer.canvas.remove()
    this.renderer.destroy()
  }

  destroy() {
    this.disposed = true
    this.pending.length = 0
    if (this.warmup !== undefined) cancelIdleCallback(this.warmup)
    this.onLoad = undefined
    this.images.clear()
    this.detach()
    for (const texture of this.textures.values()) texture.destroy(true)
    this.textures.clear()
  }
}
