import { useSyncExternalStore } from 'react'

// These are original illustrations for missing identities, ordered left to right then top to bottom.
// Dedicated figure variants share only their artwork, never their rule or skill IDs.
const sheets = [
  ['mobile-yang-hui-yu','mobile-shi-chang-shi','card:sima-fu','card:chen-shi',
   'card:duan-qiao-xiao','card:luo-tong','card:shi-yan-liang','card:chen-tai',
   'card:xi-zheng','card:wang-yue','card:wang-tao','card:wu-ban'],
  ['card:xue-ling-yun','card:bian-xi','card:cao-an-min','card:dong-wan',
   'card:fei-yao','mobile-bing-yuan','mobile-su-yue','mobile-che-li-ji',
   'ol-wang-ai','clan:xun-guan','ol-cao-jin-yu','ol-zhang-man-cheng'],
  ['mobile-cui-yan-mao-jie','mobile-pei-xiu','ol-liu-ye','card:jie-du-ji',
   'card:gan-fu-ren','card:jiang-qin','card:ji-ling','card:jiang-wan-fei-yi',
   'card:lei-tong','card:chen-wu-dong-xi','card:mi-fu-ren','card:ma-teng'],
  ['card:li-jue-guo-si','card:zang-ba','card:wu-pu','card:zong-yu',
   'card:gongsun-du','card:chen-gui','card:zhang-kai','card:wei-wen-zhuge-zhi',
   'card:zhang-xuan','card:xiang-lang','card:zhao-ang','card:bian-yue'],
  ['card:cai-mao-zhang-yun','guandu:han-meng','guandu:xin-ping','guandu:chun-yu-qiong',
   'jiange:fu-di-bi-an','jiange:shi-huo-suan-ni','jiange:chi-yu-zhu-que','jiange:ling-jia-xuan-wu'],
  ['ghost:chi','ghost:mei','ghost:wang','ghost:liang','ghost:ma-mian',
   'ghost:niu-tou','ghost:bai-wu-chang','ghost:hei-wu-chang','ghost:luo-cha','ghost:ye-cha'],
  ['mobile-shi-lv-yi','mobile-shi-zhang-ren','mobile-shi-huang-chong','mobile-shi-chen-jiao'],
]
const shared: Record<string,string> = {
  'anniversary-sima-fu':'card:sima-fu', 'ol-pei-xiu':'mobile-pei-xiu',
  'guandu:liu-ye':'ol-liu-ye','guandu:zang-ba':'card:zang-ba',
}
const sheetFor = new Map(sheets.flatMap((list,n) => list.map(id=>[id,n] as const)))
const loading = new Set<number>()
const urls = new Map<string,string>()
const listeners = new Set<() => void>()
let revision = 0
function subscribe(callback:()=>void) { listeners.add(callback); return () => listeners.delete(callback) }
export function useArtworkUpdates() { useSyncExternalStore(subscribe,()=>revision) }
export function artworkChanged() {
  revision++
  listeners.forEach(update=>update())
}

async function prepare(sheet: number) {
  const image = new Image()
  image.src = '/portraits/scroll-' + (sheet+1) + '.png'
  await image.decode()
  const slots = sheets[sheet]
  const columns = slots.length === 10 ? 5 : slots.length === 4 ? 2 : 4
  const width=image.naturalWidth/columns
  const height=image.naturalHeight/(slots.length/columns)
  await Promise.all(slots.map((id,i) => new Promise<void>((resolve,reject) => {
    // A small inset keeps neighboring tiles outside the sampling area on fractional layouts.
    const canvas=document.createElement('canvas')
    canvas.width=Math.floor(width)-6
    canvas.height=Math.floor(height)-6
    const context=canvas.getContext('2d')
    if (!context) { reject(); return }
    context.drawImage(image,Math.round(i%columns*width)+3,Math.round(Math.floor(i/columns)*height)+3,
      canvas.width,canvas.height,0,0,canvas.width,canvas.height)
    canvas.toBlob(blob => {
      if (blob) urls.set(id,URL.createObjectURL(blob))
      resolve()
    })
  })))
  artworkChanged()
}

export function originalPortrait(key: string) {
  const id=shared[key] ?? key
  const sheet=sheetFor.get(id)
  if (sheet === undefined) return
  if (!loading.has(sheet) && typeof Image !== 'undefined') {
    loading.add(sheet)
    void prepare(sheet).catch(() => { loading.delete(sheet) })
  }
  return urls.get(id) ?? '/art/lobby-river-city.png'
}
