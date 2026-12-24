import { expect, test } from '@playwright/test'

test('新手教学的四课通过真实选牌、目标和确认完成，独立于正式房间', async ({ page }) => {
  test.setTimeout(120000)
  const roomRequests: string[] = []
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  page.on('request', request => {
    if (request.method() !== 'GET' && new URL(request.url()).pathname.startsWith('/api/rooms')) roomRequests.push(request.url())
  })
  await page.emulateMedia({ reducedMotion: 'reduce' })
  await page.goto('/#tutorial')
  const button = (name: string) => page.getByRole('button', { name, exact: true })
  await expect(page.locator('.lesson-link')).toHaveCount(4)
  await button('使用杀').click()
  const available = page.locator('.hand-card.playable[aria-pressed=false]')
  const pick = async () => available.first().click({ position: { x: 11, y: 26 } })
  const confirm = page.locator('.decision .primary:enabled')
  for (const [index, kind] of ['PlayCard', 'RespondDodge', 'PlayCard', 'DiscardCards'].entries()) {
    await expect(page.locator('.decision')).toHaveAttribute('data-prompt', kind, { timeout: 30000 })
    await expect(button('结束出牌')).toHaveCount(0)
    if (index === 0) {
      await pick()
      await button('重练本课').click()
      await expect(page.locator('.hand-card[aria-pressed=true]')).toHaveCount(0)
    }
    await pick()
    if (index === 0) await page.locator('.fighter.available:not(.self) .face').first().click()
    if (index === 3) {
      for (let i = 0; i < 10 && !await confirm.count(); i++) await pick()
      await expect(page.locator('.hand-card[aria-pressed=true]').nth(1)).toBeVisible()
    }
    await confirm.click()
    await expect(page.locator('.lesson-banner b')).toHaveText(index === 3 ? '演练完成' : '本课完成')
    await expect(available).toHaveCount(0)
    await button(index === 3 ? '返回大厅' : '下一课').click()
  }
  await expect(page.locator('.lesson-table')).toHaveCount(0)
  expect(roomRequests).toEqual([])
  expect(errors).toEqual([])
})

test('窄屏可以任选一课、查看提示、重练和返回目录', async ({ page }) => {
  await page.setViewportSize({ width: 375, height: 780 })
  await page.goto('/#tutorial')
  await page.getByRole('button', { name: '用桃回血' }).click()
  await expect(page.locator('.lesson-banner')).toBeVisible({ timeout: 30000 })
  await expect(page.getByRole('button', { name: '重练本课' })).toBeInViewport()
  await page.getByRole('button', { name: '课程目录' }).click()
  await expect(page.locator('.lesson-link')).toHaveCount(4)
})
