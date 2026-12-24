import { expect, test, type Page } from '@playwright/test'
import type { Setup } from '../src/shanhe/protocol'

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })
const portraits = (page: Page) => page.locator('.sh-recruits button[aria-pressed]')
const pool = (page: Page) => page.getByRole('dialog', { name: '将池', exact: true })

// Keep real art, identities, skills and entry points. Limit the catalog so
// applying a plan gives an exact five-character draw, independent of RNG.
async function open(page: Page) {
  const setup: Setup = await (await page.request.get('/api/shanhe/setup')).json()
  const kept = ['classic:guan-yu', 'boundary:guan-yu', 'classic:zhao-yun',
    'classic:zhang-fei', 'classic:ma-chao', 'classic:liu-bei', 'classic:sun-quan']
  setup.generals = setup.generals.filter(g => kept.includes(g.id))
  for (const g of setup.generals) if (g.id.endsWith(':guan-yu')) g.characterId = 'character:guan-yu'
  await page.route('**/api/shanhe/setup', route => route.fulfill({ json: setup }))
  await page.goto('/#shanhe')
  await button(page, '将池').click()
  await expect(pool(page)).toBeVisible()
}

test('山河图 · 方案只限制随机五将，武将版本单独禁用，同一角色只计一次', async ({ page }) => {
  const commands: string[] = []
  page.on('request', request => {
    if (request.url().endsWith('/api/shanhe/command')) commands.push(request.postDataJSON().operation)
  })
  await open(page)
  await button(page, '方案二').click()
  await button(page, '重命名方案').click()
  await page.getByRole('textbox', { name: '方案名称' }).fill('蜀将')
  await button(page, '确定').click()
  await button(page, '蜀').click()
  await button(page, '仅用筛选结果').click()
  await button(page, '禁用 赵云 · 标准').click()
  await expect(pool(page).getByRole('alert')).toContainText('5 名不同角色')
  await expect(button(page, '禁用 赵云 · 标准')).toBeVisible()

  const search = pool(page).getByRole('searchbox')
  await search.fill('武圣')
  await button(page, '标准').click()
  await expect(pool(page).locator('[data-general]')).toHaveCount(1)
  await button(page, '禁用 关羽 · 标准').click()
  await expect(pool(page).getByRole('alert')).toHaveCount(0)
  await button(page, '全部').click()
  await search.clear()
  await button(page, '全部势力').click()
  await button(page, '仅看已禁').click()
  await expect(pool(page).locator('[data-general]')).toHaveCount(2)
  await button(page, '方案应用').click()
  await expect(pool(page)).toHaveCount(0)

  await button(page, '新的征程').click()
  await expect(portraits(page)).toHaveCount(5)
  await expect(portraits(page).filter({ hasText: '界关羽' })).toHaveCount(1)
  await expect(portraits(page).filter({ hasText: '孙权' })).toHaveCount(0)
  await button(page, '自选武将').click()
  await page.getByRole('searchbox', { name: '搜索武将' }).fill('classic:guan-yu')
  await expect(portraits(page)).toHaveCount(1)
  await expect(portraits(page)).toContainText('关羽')
  await page.reload()
  await button(page, '将池').click()
  await expect(button(page, '蜀将')).toHaveAttribute('aria-current', 'true')
  await button(page, '全部启用').click()
  await page.keyboard.press('Escape')
  await button(page, '将池').click()
  await expect(button(page, '启用 孙权 · 标准')).toBeVisible()
  expect(commands).toEqual([])
})

test('山河图 · 将池忽略过期武将，当前方案凑不齐五人时恢复完整候选', async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('card.shanhe.roster', JSON.stringify({
      active: 0,
      plans: [
        { name: '失效方案', banned: ['classic:ma-chao', 'classic:liu-bei'] },
        { name: '旧名单', banned: ['classic:sun-quan', 'removed:general'] },
      ],
    }))
  })
  await open(page)
  await expect(pool(page).locator('[data-general][aria-pressed=true]')).toHaveCount(0)
  await button(page, '旧名单').click()
  await expect(pool(page).locator('[data-general][aria-pressed=true]')).toHaveCount(1)
  await expect(pool(page)).toContainText('1 / 7')
  await button(page, '仅看已禁').click()
  await button(page, '启用筛选结果').click()
  await expect(pool(page)).toContainText('此方案没有禁用武将')
})

test('山河图 · 手机上按版本应用完整将池，异步画像就绪且不影响其他浏览器玩家', async ({ page, browser }) => {
  await page.setViewportSize({ width: 375, height: 812 })
  await page.goto('/#shanhe')
  await button(page, '将池').click()
  await button(page, '下一组版本').click()
  await button(page, '移动版').click()
  const portraitsInPool = pool(page).locator('[data-general]')
  await expect.poll(() => portraitsInPool.count()).toBeGreaterThanOrEqual(5)
  await expect.poll(() => portraitsInPool.evaluateAll(items => items.every(item => {
    const image = item.querySelector('img')
    return image && !image.classList.contains('pool-insignia') && image.naturalWidth > 0
  })), { timeout: 15000 }).toBeTruthy()
  const setup: Setup = await (await page.request.get('/api/shanhe/setup')).json()
  const allowed = new Set(setup.generals.filter(g => g.rosterCategory === '移动版').map(g => g.id))
  await button(page, '仅用筛选结果').click()
  await button(page, '方案应用').click()
  await button(page, '新的征程').click()
  await expect(portraits(page)).toHaveCount(5)
  const candidates = await portraits(page).evaluateAll(items => items.map(item => item.getAttribute('data-general')))
  expect(candidates.every(id => id && allowed.has(id))).toBeTruthy()

  const other = await browser.newPage()
  try {
    await other.goto(page.url())
    await button(other, '将池').click()
    await button(other, '仅看已禁').click()
    await expect(pool(other)).toContainText('此方案没有禁用武将')
  } finally { await other.close() }
})
