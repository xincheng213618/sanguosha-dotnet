import { expect, test, type Locator, type Page } from '@playwright/test'
import type { JoinRoomResult, RoomReply } from '../src/game/protocol'

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })
type Clicks = { hand: number; materials: number; targets: number; responses: number }
// A receipt can include all four AI turns. Even reduced motion presents the
// public cards in order before the next prompt or result is actionable.
const afterPlays = { timeout: 30000 }

// Read the receipt of a real UI click. The test never constructs a play, posts
// a command, or chooses an action by an ID or by another seat's private state.
async function clickAndRead<T>(page: Page, control: Locator, path: string, ordering?:number): Promise<T> {
  const [receipt] = await Promise.all([
    page.waitForResponse(async r => {
      if (r.request().method() !== 'POST' || new URL(r.url()).pathname !== path) return false
      // A single click on 观星 submits several placements. Do not try to
      // interact with an intermediate receipt while the next one is in flight.
      if (ordering == null || !r.ok()) return true
      const step:RoomReply = await r.json()
      return !step.accepted || step.view.game?.pendingDecision?.deckReorder?.frameId !== ordering
    }, { timeout:45000 }),
    control.click({ timeout: 7000 }),
  ])
  expect(receipt.ok(), 'Room response ' + receipt.status()).toBeTruthy()
  return receipt.json()
}

async function choose(page: Page, kind: string, clicks: Clicks): Promise<Locator> {
  if (kind === 'SelectHarvestCard') {
    const face = page.locator('.harvest-slot:enabled').first()
    await expect(face).toBeVisible(afterPlays)
    clicks.materials++
    return face
  }
  const prompt = page.locator('.decision')
  await expect(prompt).toHaveAttribute('data-prompt', kind, afterPlays)
  await expect(page.locator('.decision button:enabled, .hand-card.playable, .fighter.available').first()).toBeVisible()
  const hand = page.locator('.hand-card.playable[aria-pressed=false]')
  const materials = prompt.locator('.available-materials button:enabled[aria-pressed=false]')
  const gear = page.locator('.gear button.usable[aria-pressed=false]')
  const confirm = prompt.locator('.actions .primary:enabled')
  const options = prompt.locator(':is(.action-options,.actions) button:enabled:not(.primary,.secondary,.advice)')
  const other = page.locator('.fighter.available:not(.self) .face[aria-pressed=false]')
  const self = page.locator('.fighter.available.self .face[aria-pressed=false]')

  // Hand cards overlap when the hand is large. The rank is always exposed.
  async function selectHand() {
    await hand.first().click({ position: { x: 12, y: 28 }, timeout: 5000 })
    clicks.hand++
  }
  if (kind === 'DiscardCards') {
    const limit = await hand.count()
    for (let i = 0; i < limit && !await confirm.count(); i++) await selectHand()
    await expect(confirm).toBeVisible()
    return confirm
  }
  if (await hand.count()) await selectHand()
  else if (await materials.count()) {
    await materials.first().click({ timeout: 5000 })
    clicks.materials++
  } else if (kind === 'PlayCard') return button(page, '结束出牌')
  else if (await gear.count()) {
    // With an empty hand, 流离 can still pay directly from an equipped card.
    await gear.first().click()
    clicks.materials++
  }

  // A single target usually resolves a card. Borrowed Sword needs a second
  // portrait. An exact menu option can resolve a conversion or a response.
  for (let i = 0; i < 5 && !await confirm.count(); i++) {
    const target = await other.count() ? other.first() : self.first()
    if (!await target.count()) break
    await target.click({ timeout: 5000 })
    clicks.targets++
    if (await options.count()) break
  }
  if (await confirm.count()) {
    if (kind === 'PlayCard' && await prompt.getByText('已选【杀】，请确认目标',{exact:true}).count()) {
      // Selecting the normal/fire branch remains a local decision until the
      // player explicitly accepts or declines the equipped fan.
      await confirm.click()
      await expect(prompt).toHaveAttribute('data-prompt','ZhuqueFan')
      return prompt.getByRole('button',{name:'不发动',exact:true})
    }
    return confirm
  }
  const activate = page.locator('.skill-rail .skill-button.usable')
  if (!await options.count() && await activate.count()) {
    await activate.first().click()
    if (await hand.count()) await selectHand()
    if (await confirm.count()) return confirm
  }
  const accept = prompt.locator(':is(.action-options,.actions) button:enabled:not(.primary,.secondary,.advice):not(.decline)')
  if (await accept.count()) return accept.first()
  await expect(options.first(), 'No visible choice for ' + kind).toBeVisible()
  return options.first()
}

test('五人军争快速局通过牌桌点击完成选将、出牌、响应和结算', async ({ page }) => {
  test.setTimeout(240000)
  const errors: string[] = []
  const clicks: Clicks = { hand: 0, materials: 0, targets: 0, responses: 0 }
  page.on('pageerror', e => errors.push(e.message))
  page.on('response', r => {
    if (r.status() >= 400) errors.push(new URL(r.url()).pathname + ' ' + r.status())
  })
  await page.emulateMedia({ reducedMotion: 'reduce' })
  await page.goto('/')
  await button(page, '设置').click()
  const effects = page.getByRole('switch', { name: '战斗特效' })
  if (await effects.isChecked()) await effects.click()
  await expect(effects).not.toBeChecked()
  await button(page, '完成').click()
  await button(page, '五人身份').click()
  await button(page, '军争').click()
  try {
    const join = await clickAndRead<JoinRoomResult>(page, button(page, '快速开局'), '/api/rooms/quick')
    expect(join.view.room.modeId).toBe('identity:lan-military-5')
    const input = '/api/rooms/' + join.view.room.id + '/input'
    const candidates = page.locator('.candidate')
    await expect(candidates.first()).toBeVisible()
    const preferred = candidates.filter({ has: page.getByRole('heading', { name: /诸葛亮|赵云|郭嘉|关羽/ }) })
    await (await preferred.count() ? preferred : candidates).first().click()
    let reply = await clickAndRead<RoomReply>(page, button(page, '确认出征'), input)
    expect(reply.accepted, reply.error ?? 'General selection rejected').toBeTruthy()
    await expect(page.locator('.fighter')).toHaveCount(5)
    let steps = 0
    const prompts = new Set<string>()
    while (reply.view.room.phase === 'Playing') {
      expect(++steps, 'No terminal result after 500 decisions').toBeLessThanOrEqual(500)
      const { game } = reply.view
      const kind = game?.pendingDecision?.kind
      if (!kind || !game) throw Error('The quick game stopped without a human decision')
      prompts.add(kind)
      if (kind !== 'PlayCard' && kind !== 'DiscardCards') clicks.responses++
      const submit = await choose(page, kind, clicks)
      reply = await clickAndRead<RoomReply>(page, submit, input, game.pendingDecision?.deckReorder?.frameId)
      expect(reply.accepted, reply.error ?? 'Rejected ' + kind).toBeTruthy()
      expect(reply.view.game!.revision).toBeGreaterThan(game.revision)
    }
    expect(reply.view.room.phase).toBe('Completed')
    expect(reply.view.summary?.summary.players.filter(p=>p.isHuman)).toHaveLength(1)
    expect(reply.view.summary?.summary.players.find(p=>p.isHuman)?.seat).toEqual(reply.view.viewerSeat)
    await expect(page.locator('.outcome')).toHaveText(/获胜|平局/, afterPlays)
    await expect(page.locator('.result, .match-stats tbody tr')).toHaveCount(5)
    console.log({ winner: reply.view.game?.winner, steps, clicks, prompts: [...prompts] })
    // Reconnecting to a finished room must produce the same per-seat result, even after reloading.
    await page.reload()
    await expect(page.locator('.match-stats tbody tr')).toHaveCount(5)
    await button(page, '返回大厅').click()
    await expect(button(page, '快速开局')).toBeVisible()
    await button(page, '对局战绩').click()
    await expect(page.locator('.history-list button')).toHaveCount(1)
    await expect(page.locator('.match-stats tbody tr')).toHaveCount(5)
    await expect(page.locator('.match-stats tr.mine')).toHaveCount(1)
    expect(await page.evaluate(() => sessionStorage.getItem('card.seat'))).toBeNull()
    expect(errors).toEqual([])
  } catch (error) {
    await test.info().attach('牌局中断时的界面',{body:await page.screenshot(),contentType:'image/png'})
    throw error
  } finally {
    // Only this isolated Playwright context can own the quick room.
    if (await button(page, '离开').isVisible()) {
      await button(page, '离开').click({ timeout: 1500 }).catch(() => {})
      await button(page, '确认离开').click({ timeout: 1500 }).catch(() => {})
    }
  }
})
