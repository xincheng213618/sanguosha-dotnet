import { test, expect, type Page } from '@playwright/test'
import type { Command, Expedition, JourneyView } from '../src/shanhe/protocol'

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })

// Use the game's actual catalog and offers. Freeze only the decision being
// examined, so UI drafts, cancellations and emitted wire commands stay observable.
async function scene(page: Page, arrange: (run: Expedition) => (command: Command) => void) {
  const { version } = await (await page.request.get('/api/shanhe')).json()
  const response = await page.request.post('/api/shanhe/command', {
    headers: { 'X-Card-Shanhe': '1' },
    data: { version, operation: 'start', edition: 'lords-dong-2026', difficulty: 1, rank: 5, id: 'classic:guan-yu' },
  })
  expect(response.ok()).toBeTruthy()
  const state: JourneyView = await response.json()
  const update = arrange(state.run!)
  const calls: Command[] = []
  await page.route('**/api/shanhe', r => r.fulfill({ json: state }))
  await page.route('**/api/shanhe/command', r => {
    const command: Command = r.request().postDataJSON()
    calls.push(command)
    update(command)
    return r.fulfill({ json: state })
  })
  await page.goto('/#shanhe')
  return calls
}

test('山河图 · 奇遇出现时不自动遮挡选项，移动或点击后可以查阅', async ({ page }) => {
  const calls = await scene(page, run => {
    run.phase = 'NodeChoice'
    run.currentKind = 'Event'
    run.currentStoryEventName = '同行相助'
    run.nodeChoices = [{ id: 'decline', name: '婉言谢绝', description: '谢绝帮手，获得 200 铜币。',
      goldCost: 0, hpCost: 0, leavesNode: true, reward: null, rewardId: null }]
    return () => { run.phase = 'Map' }
  })
  const artwork = page.locator('.story-art')
  // Browsers send boundary events if the previous map location was under the cursor.
  await artwork.dispatchEvent('pointerover', { pointerType: 'mouse' })
  await expect(page.getByRole('tooltip')).toHaveCount(0)
  await artwork.hover()
  await expect(page.getByRole('tooltip')).toContainText('谢绝帮手')
  await artwork.click()
  await expect(page.getByRole('dialog', { name: '查看婉言谢绝详情' })).toContainText('200 铜币')
  await page.keyboard.press('Escape')
  await expect(page.locator('.story-select')).toBeEnabled()
  expect(calls).toEqual([])
})

test('山河图 · 营地 Escape 只撤销暂选，确定只提交当前选项', async ({ page }) => {
  const calls = await scene(page, run => {
    run.phase = 'NodeChoice'
    run.currentKind = 'Camp'
    const base = run.shopItems[0].reward!
    run.nodeChoices = ['draw', 'maxhp'].map((id, index) => ({
      id, name: index ? '体力上限+1' : '摸牌数+1', rewardId: 'chapter-rest-' + id,
      leavesNode: true, goldCost: 0, hpCost: 0, description: '',
      reward: { ...base, skillId: null, bonuses: { maxHp: index, draw: 1 - index, slash: 0, initialHand: 0 } },
    }))
    return () => { run.phase = 'Map' }
  })
  const confirm = button(page, '确认休整')
  await expect(confirm).toBeDisabled()
  await page.getByRole('button', { name: /道具，体力上限/ }).click()
  const draw = page.getByRole('button', { name: /道具，摸牌/ })
  await draw.click()
  await expect(draw).toHaveAttribute('aria-pressed', 'true')
  await page.keyboard.press('Escape')
  await expect(draw).toHaveAttribute('aria-pressed', 'false')
  await page.keyboard.press('Escape')
  await expect(confirm).toBeDisabled()
  expect(calls).toHaveLength(0)
  await draw.click()
  await confirm.click()
  await expect(confirm).toHaveCount(0)
  expect(calls).toMatchObject([{ operation: 'choice', id: 'draw' }])
})

test('山河图 · 集市移除已暂选的战法后不能领取过期候选', async ({ page }) => {
  const calls = await scene(page, run => {
    run.phase = 'Reward'
    run.isChapterMarketUnlocked = true
    const [buy, other] = run.shopItems.filter(({ reward }) =>
      reward && !reward.skillId && !reward.startingCards?.length && !reward.startingEquipment?.length)
    run.shopItems = [{ ...buy, goldCost: 0, canPurchase: true, state: 'Available' }]
    run.rewardOffers = [buy.reward!, other.reward!]
    return () => { run.rewardOffers = [other.reward!] }
  })
  await page.locator('button.spoils-card').first().click()
  await expect(button(page, '确认领取')).toBeEnabled()
  await button(page, '集市').click()
  await button(page, '搜索商品').click()
  await page.locator('.sh-product-rule summary').click()
  await expect(page.locator('.stall-detail')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(page.locator('.stall-detail')).toBeHidden()
  await expect(page.getByRole('searchbox')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(page.getByRole('searchbox')).toBeHidden()
  await page.keyboard.press('Escape')
  await expect(button(page, '确认领取')).toBeEnabled()
  expect(calls).toHaveLength(0)
  await button(page, '集市').click()
  await page.locator('.stall-item .sh-purchase').click()
  await expect(page.locator('button.spoils-card')).toHaveCount(1)
  await button(page, '关闭').click()
  await expect(button(page, '确认领取')).toBeDisabled()
  expect(calls).toMatchObject([{ operation: 'buy' }])
})

test('山河图 · 分组总览和长规则只读，折换后仍需确认结算', async ({ page }) => {
  const calls = await scene(page, run => {
    run.phase = 'Reward'
    const reward = run.shopItems.find(i => i.reward?.skillId)!.reward!
    const group = { id: 'skills', name: '技能', isResolved: false, isSkipped: false, skipGold: 100, canSkip: true,
      selectedReward: null, offers: [{ ...reward, description: ('技能说明。' + reward.description).repeat(15) }] }
    const summary = { title: '追加奖励', isBonusOnly: true, fixedGold: 0, skillSlots: 0, canConfirm: false, groups: [group] }
    run.bossRewardSummary = summary
    return command => {
      if (command.operation === 'skip') group.isResolved = group.isSkipped = summary.canConfirm = true
      if (command.operation === 'confirm') run.phase = 'Map'
    }
  })
  const enter = page.locator('.spoils-group')
  await enter.click()
  const card = page.locator('button.spoils-card')
  await card.press('PageDown')
  expect(await card.locator('.spoils-description').evaluate(area => area.scrollTop)).toBeGreaterThan(0)
  await expect(card).toHaveAttribute('aria-pressed', 'false')
  await card.click()
  await page.keyboard.press('Escape')
  await expect(card).toHaveAttribute('aria-pressed', 'false')
  await page.keyboard.press('Escape')
  await expect(button(page, '确认结算')).toBeDisabled()
  await enter.click()
  await page.locator('.spoils-skip').click()
  expect(calls).toHaveLength(0)
  await button(page, '确认折换').click()
  await expect(page.locator('.spoils-row')).toContainText('铜币+100')
  await button(page, '确认结算').click()
  await expect(page.locator('.sh-spoils')).toHaveCount(0)
  expect(calls).toMatchObject([{ operation: 'skip', group: 'skills' }, { operation: 'confirm' }])
})
