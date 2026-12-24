import { createContext, useContext } from 'react'
import type { Act, Available, Command, JourneyView, SaveKind, Selection, Setup } from './protocol'
import type { Profile } from '../preferences'

const prefix = '/api/shanhe'

export class JourneyError extends Error {
  status: number
  constructor(message: string, status: number) {
    super(message)
    this.status = status
  }
}

export async function read<T>(path: string, signal?: AbortSignal, body?: string | File): Promise<T> {
  const result = await fetch(prefix + path, {
    method: body ? 'POST' : 'GET', signal, body,
    headers: body ? { 'Content-Type': 'application/json', 'X-Card-Shanhe': '1' } : undefined,
  })
  if (!result.ok) {
    const message = (await result.json().catch(() => null))?.error
    throw new JourneyError(message || '山河图暂时无法响应，请重试。', result.status)
  }
  return result.json()
}

export const command = (version: string, action: Command) =>
  read<JourneyView>('/command', undefined, JSON.stringify({ ...action, version }))
export const upload = (version: string, kind: SaveKind, file: File) =>
  read<JourneyView>('/import/' + kind + '?version=' + version, undefined, file)
export const download = (kind: SaveKind) => prefix + '/export/' + kind
export const report = (error: unknown) => error instanceof JourneyError ? error.message : '连接中断，请检查网络后同步进度。'

export const Journey = createContext<{
  view: JourneyView
  setup: Setup
  profile: Profile
  selection: Selection
  available?: Available
  busy: boolean
  act: Act
} | null>(null)

export function useJourney() {
  const value = useContext(Journey)
  if (!value) throw new Error('Missing expedition')
  return value
}

export const ranks = ['基础', '备战', '骁勇', '精锐', '重生']
export const rankRules = [
  '使用武将原有的体力、起手和摸牌数量。',
  '起手牌 +1。',
  '体力及上限 +1，起手牌 +1，出杀次数 +1。',
  '体力及上限 +1，起手牌 +2，摸牌数 +1，出杀次数 +1。',
  '体力及上限 +2，起手牌 +2，摸牌数 +1，出杀次数 +1。每次征程可重生一次，回复至 5 体力后获得 5 张牌。',
]
export const rarity = ['普通', '普通', '稀有', '史诗', '传说']
export const tierLabel = (source: boolean, level: number, setup: Setup) => source
  ? setup.tiers.find(item => item.sourceId === level)?.name ?? level + ' 阶'
  : ['普通', '困难', '极难'][level - 1]

export function formatDate(when: string) {
  return new Date(when).toLocaleString('zh-CN', {
    month: 'long', day: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false,
  })
}

export const clean = (label: string) => label.split(' · ').at(-1) || label
