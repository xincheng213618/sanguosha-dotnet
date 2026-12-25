import { expect, test, type Page } from '@playwright/test'
import { action, room } from './fixtures'
import type { PlayerSnapshot } from '../src/game/protocol'

async function start(page: Page, hero: Partial<PlayerSnapshot>) {
  const view = room([action('sha','Slash',[1],[1]),action('end','EndPlay')])
  view.room.id = '837941'
  Object.assign(view.game!.players[0],hero)
  let sent = 0
  await page.addInitScript(roomId => sessionStorage.setItem('card.seat', JSON.stringify({
    roomId,token:'b'.repeat(64),seat:0,
  })),view.room.id)
  await page.route('**/api/rooms/837941', route => route.fulfill({json:view}))
  await page.routeWebSocket('**/stream',ws => ws.onMessage(() => ws.send(JSON.stringify(view))))
  await page.route('**/api/rooms/837941/input', r => {
    ++sent
    return r.fulfill({json:{view,accepted:true,error:null}})
  })
  await page.goto('/')
  const shirt = page.getByRole('button',{name:'选择皮肤',exact:true})
  await expect(shirt).toHaveCount(1)
  await expect(page.locator('.station .change-skin')).toHaveCount(0)
  const picker = page.getByRole('dialog',{name:'选择皮肤'})
  return {shirt,picker,face:page.locator('.self [data-fx-portrait]'),sent:()=>sent}
}

test('在自己武将上换肤，保留已选手牌，只写本机偏好并在重进后生效',async ({page}) => {
  const {shirt,picker,face,sent} = await start(page,{generalId:'classic:guan-yu',generalName:'关羽'})
  await page.locator('.hand-card[data-card-id="1"]').click()
  const current = await face.getAttribute('src')
  await shirt.click()
  const options = picker.locator('.skin-grid button')
  await expect(options.first()).toHaveAttribute('aria-pressed','true')
  const src = await options.nth(1).locator('img').getAttribute('src')
  expect(src).not.toBe(current)
  await options.nth(1).click()
  await expect(picker).toHaveCount(0)
  await expect(face).toHaveAttribute('src',src!)
  await shirt.click()
  await expect(options.nth(1)).toHaveAttribute('aria-pressed','true')
  await page.keyboard.press('Escape')
  await expect(picker).toHaveCount(0)
  await expect(page.locator('.hand-card[aria-pressed=true]')).toHaveCount(1)
  expect(sent()).toBe(0)
  await page.reload()
  await expect(face).toHaveAttribute('src',src!)
})

test('周仓只列出项目当前版本已有的经典形象，小屏可关闭并返回原桌',async ({page}) => {
  await page.setViewportSize({width:360,height:740})
  const {shirt,picker,face} = await start(page,{generalId:'classic:zhou-cang',generalName:'周仓'})
  await shirt.click()
  await expect(picker.locator('.skin-grid img')).toHaveCount(1)
  await expect(picker.getByText('使用中')).toBeVisible()
  await expect(picker.locator('.skin-grid img')).toHaveAttribute('src',/official-zhou-cang\.png/)
  await picker.getByRole('button',{name:'关闭'}).click()
  await expect(face).toBeVisible()
})

test('双将的副将皮肤按独立编号保存，切换不亮出暗将',async ({page}) => {
  await page.setViewportSize({width:812,height:375})
  const {shirt,picker,face,sent} = await start(page,{
    generalId:'classic:zhou-cang',generalName:'周仓',secondaryGeneralId:'classic:guan-yu',
    secondaryGeneralName:'关羽',isSecondaryGeneralPublic:false,
  })
  await shirt.click()
  await picker.getByRole('button',{name:'关羽',exact:true}).click()
  const alternative = picker.locator('.skin-grid button').nth(1)
  const src = await alternative.locator('img').getAttribute('src')
  await alternative.click()
  await expect(face.first()).toHaveAttribute('src',/official-zhou-cang\.png/)
  await expect(face.nth(1)).toHaveAttribute('src',src!)
  await expect(page.locator('.self .pair-state')).toContainText('副暗')
  expect(sent()).toBe(0)
})
