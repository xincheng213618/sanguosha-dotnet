import { useMemo, useRef, useState } from 'react'
import { BookOpen, Check, ChevronDown, ChevronUp, Copy, PencilLine, Plus, Search, Trash2 } from 'lucide-react'
import { Modal } from '../Controls'
import { clean, formatDate, rarity, tierLabel, useJourney } from './api'
import { Mark } from './Rewards'
import { rewardText } from './rewardText'
import type { CodexNode, Command } from './protocol'

const title = ['研习路线', '引导任务', '征程记录']

function PlanActions() {
  const { view, busy, act } = useJourney()
  const { loadoutPlans: plans, selectedLoadoutPlanId: id } = view.profile
  const plan = plans.find(item => item.id === id)!
  const [name, setName] = useState('')
  const [dialog, show] = useState('')
  function edit(kind: string) {
    setName(kind === '重命名' ? plan.name : kind === '复制' ? (plan.name.slice(0, 20) + ' 副本') : '')
    show(kind)
  }
  const submit = async () => {
    const operation = dialog === '删除' ? 'plan-delete' : dialog === '重命名' ? 'plan-rename' : 'plan-create'
    if (await act({ operation, id, name, copy: dialog === '复制' })) show('')
  }
  return <>
    <div className="sh-plan-actions">
      <select aria-label="战法方案" disabled={busy} value={id}
        onChange={event => act({ operation: 'plan-select', id: event.target.value })}>
        {plans.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
      </select>
      {[['新建', Plus], ['复制', Copy], ['重命名', PencilLine], ['删除', Trash2]].map(([label, Icon], index) =>
        <button key={index} aria-label={label + '方案'} title={label + '方案'} className="icon"
          disabled={busy || (index < 2 && plans.length >= 8) || (index === 3 && plans.length < 2)}
          onClick={() => edit(String(label))}><Icon/></button>)}
    </div>
    {dialog && <Modal title={dialog + '方案'} close={() => show('')}>
      <form onSubmit={event => { event.preventDefault(); void submit() }}>
        {dialog === '删除' ? <p>确认删除「{plan.name}」？已研习的战法将保留。</p> :
          <input aria-label="方案名称" autoFocus placeholder="输入方案名称" value={name} maxLength={24}
            onChange={event => setName(event.target.value)}/>}
        <button className="primary wide" disabled={busy || (dialog !== '删除' && !name.trim())}>确认{dialog}</button>
      </form>
    </Modal>}
  </>
}

function route(entries: CodexNode[], target: CodexNode, unlocked: string[]) {
  const all = new Map(entries.map(e => [e.id, e]))
  const visited = new Set<number>()
  const nodes: CodexNode[] = []
  const add = (item: CodexNode) => {
    if (unlocked.includes(item.key) || visited.has(item.id)) return
    visited.add(item.id)
    for (const parent of [...item.parents, ...item.conditions]) add(all.get(parent)!)
    nodes.push(item)
  }
  add(target)
  return nodes
}

function Research() {
  const { view, setup, selection, available, busy, act } = useJourney()
  const book = view.profile
  const [node, selectNode] = useState(setup.codex[0])
  const [slot, setSlot] = useState(0)
  const [word, search] = useState('')
  const [confirm, prompt] = useState<Command>()
  const scroller = useRef<HTMLDivElement>(null)
  const entries = setup.codex
  const index = useMemo(() => new Map(entries.map(e => [e.id, e])), [entries])
  const path = useMemo(() => route(entries, node, book.unlockedRewardIds), [entries, node, book.unlockedRewardIds])
  const cost = path.reduce((sum, n) => sum + n.cost, 0)
  const researched = book.unlockedRewardIds.includes(node.key)
  const owned = (n: CodexNode) => book.unlockedRewardIds.includes(n.key)
  const equipped = node.runtimeId && book.equippedTacticIds.includes(node.runtimeId)
  const usable = available?.nodes.includes(node.id)
  const isTactic = node.rewardType.endsWith('战法')
  const fits = setup.slotRarities[slot] >= node.rarity
  const matches = entries.filter(n => word.trim() && (n.name + n.rewardType).includes(word.trim()))
  const page = Math.max(...entries.map(e => e.layer))
  const planned = new Set(path.map(entry => entry.id))
  const active = book.equippedTacticIds[slot]
  const live = book.equippedTacticIds.filter(Boolean)
  const select = (n: CodexNode, focus = false) => {
    selectNode(n)
    if (!focus) return
    const field = scroller.current
    const hit = field?.querySelector<HTMLElement>('[data-entry="' + n.id + '"]')
    if (field && hit) field.scrollTo({ top: Math.max(0, hit.offsetTop - field.clientHeight / 2 + 44),
      left: Math.max(0, hit.offsetLeft - field.clientWidth / 2 + 52) })
  }
  const find = (step: number) => {
    const at = matches.indexOf(node)
    if (matches.length) select(matches[at < 0 ? 0 : (at + step + matches.length) % matches.length], true)
  }

  const unlock = () => prompt({ operation: 'unlock', id: String(node.id), ...selection })
  const equip = () => {
    const request: Command = { operation: 'equip', id: String(node.id), slot, ...selection }
    if (active) prompt(request)
    else void act(request)
  }
  return <div className="sh-library">
    <div className="sh-codex">
      <div className="sh-find">
        <Search size={17}/><input type="search" aria-label="搜索研习条目" value={word} placeholder="搜索战法、技能或装备"
          onKeyDown={e => { if (e.key === 'Enter') find(e.shiftKey ? -1 : 1) }}
          onChange={e => {
            const value = e.target.value
            search(value)
            const first = entries.find(item => value.trim() && (item.name + item.rewardType).includes(value.trim()))
            if (first) select(first, true)
          }}/>
        <small>{word ? matches.length + ' 项' : entries.filter(owned).length + ' / ' + entries.length}</small>
        <button className="icon" disabled={!matches.length} aria-label="上一项" onClick={() => find(-1)}><ChevronUp/></button>
        <button className="icon" disabled={!matches.length} aria-label="下一项" onClick={() => find(1)}><ChevronDown/></button>
      </div>
      <div className="sh-tree-scroll" ref={scroller}>
        <div className="sh-tree" style={{ height: page * 94 }}>
          <svg viewBox={'0 0 500 ' + page * 94} preserveAspectRatio="none" aria-hidden="true">
            {entries.flatMap(n => Array.from(new Set([...n.parents, ...n.conditions])).map(id => {
              const prior = index.get(id)!
              return <line key={id + '-' + n.id} x1={prior.lane * 100 - 50} y1={prior.layer * 94 - 47}
                x2={n.lane * 100 - 50} y2={n.layer * 94 - 47}
                className={owned(n) ? 'owned' : planned.has(n.id) ? 'planned' : n.conditions.includes(id) ? 'conditional' : ''}/>
            }))}
          </svg>
          {entries.map(n => <button key={n.id} data-entry={n.id} aria-label={n.name} aria-pressed={n === node}
            style={{ top: (n.layer - 1) * 94 + 7, left: (n.lane - 1) * 20 + 1 + '%' }}
            onClick={() => select(n)} title={n.name + ' · ' + rewardText(n.description)}
            className={'grade-' + n.rarity + (owned(n) ? ' owned' : planned.has(n.id) ? ' planned' : '') +
              (word && !matches.includes(n) ? ' muted' : '')}>
            <Mark name={n.name} id={n.runtimeId} icon={n.icon} kind={n.cardKind}/><b>{n.name}</b>
            <small>{owned(n) ? <Check size={12}/> : n.cost}</small>
          </button>)}
        </div>
      </div>
    </div>
    <aside className="sh-research">
      <PlanActions/>
      <div className="sh-slots">
        {book.equippedTacticIds.map((id, i) => {
          const entry = id && entries.find(n => n.runtimeId === id)
          return <button key={i} className={'grade-' + setup.slotRarities[i]}
            aria-label={'槽位 ' + (i + 1) + ' ' + rarity[setup.slotRarities[i]]} aria-pressed={slot === i}
            title={entry ? entry.name : rarity[setup.slotRarities[i]] + '及以下战法'}
            onClick={() => { setSlot(i); if (entry) select(entry, true) }}>
            {entry ? <Mark name={entry.name} id={entry.runtimeId} icon={entry.icon}/> : <Plus size={19}/>}
            <small>{entry ? entry.name : rarity[setup.slotRarities[i]]}</small>
          </button>
        })}
      </div>
      <div className="bar">
        <small>第 {slot + 1} 位 · {rarity[setup.slotRarities[slot]]}及以下</small>
        <button className="sh-link" disabled={!active || busy}
          onClick={() => act({ operation: 'remove', slot })}>卸下战法</button>
      </div>
      <div className={'sh-research-info grade-' + node.rarity}>
        <div className="row"><Mark name={node.name} id={node.runtimeId} icon={node.icon} kind={node.cardKind}/>
          <div><small>{rarity[node.rarity] || rarity[1]} · {node.rewardType}　{researched && '已研习'}</small>
            <h2>{node.name}</h2></div>
        </div>
        <p>{rewardText(node.description)}</p>
        {!researched && path.length > 1 && <details>
          <summary>含前置路线，共 {path.length} 项</summary>
          <p>{path.map(n => n.name).join(' → ')}</p>
        </details>}
        {!usable ? <p className="sh-notes">该篇章暂未开放此条目。</p> : !researched ?
          <button className="primary wide" disabled={busy || book.books < cost} onClick={unlock}>
            研习路线 · {cost} 图册</button> :
          isTactic ? <button className="secondary wide" disabled={busy || !!equipped || !fits} onClick={equip}>
            {equipped ? '已装备' : fits ? '装备至第 ' + (slot + 1) + ' 位' : '请先选择更高品质槽位'}
          </button> : <p className="sh-notes">下次出征可在集市或奖励中获得。</p>}
      </div>
      <small>{clean(setup.editions.find(e => e.id === selection.edition)!.name)}　·　调整仅对新征程生效。</small>
      {live.some(id => !entries.some(n => id === n.runtimeId && available?.nodes.includes(n.id))) &&
        <p className="sh-notes">本方案含当前篇章不支持的战法，出征时将跳过。</p>}
    </aside>
    {confirm && <Modal title={confirm.operation === 'unlock' ? '研习路线' : '替换战法'} close={() => prompt(undefined)}>
      <p>{confirm.operation === 'unlock' ?
        '研习「' + node.name + '」及尚未研习的前置条目，共消耗 ' + cost + ' 图册。' :
        '将第 ' + (slot + 1) + ' 位的战法替换为「' + node.name + '」。'}</p>
      <button className="primary wide" disabled={busy}
        onClick={async () => { if (await act(confirm)) prompt(undefined) }}>确认{confirm.operation === 'unlock' ? '研习' : '替换'}</button>
    </Modal>}
  </div>
}

function Tasks() {
  const { view, setup } = useJourney()
  return <div className="sh-tasks">
    <p>达到条件后自动领取图册。累计进度仅适用于 2026 配置复现。</p>
    {setup.tasks.map(t => {
      const item = view.profile.tasks.find(i => i.sourceId === t.sourceId)!
      return <article key={t.sourceId}>
        <div><b>{t.name}</b><p>{t.description}</p>
          <small>{item.claimed ? '已领取' : t.requiresScore ? '暂未开放战绩分统计' :
            Math.min(t.requiredCount, item.completed) + ' / ' + t.requiredCount}</small></div>
        <strong><BookOpen size={16}/>{t.bookReward}</strong>
      </article>
    })}
  </div>
}

function Records() {
  const { view, setup } = useJourney()
  const records = [...view.profile.runRecords].sort((a, b) => b.completedAtUtc.localeCompare(a.completedAtUtc))
  return <div className="sh-tasks">
    {!records.length && <p>征程结束后，将在此记录沿途战绩与所得图册。</p>}
    {records.map(item => <article key={item.expeditionKey}>
      <div><b>{item.won ? '通关' : '结束'}　{item.playerGeneralName} · {item.campaignName}</b>
        <p>{item.endingText}</p>
        <small>{formatDate(item.completedAtUtc)}　{tierLabel(!!item.sourceDifficultyId, item.difficulty, setup)} ·
          {item.completedNodes} 处地点 · {item.battles} 场战斗</small>
      </div>
      <strong><BookOpen size={16}/>+{item.booksEarned}</strong>
    </article>)}
  </div>
}

export function Book({ close }: { close: () => void }) {
  const { view } = useJourney()
  const [tab, change] = useState(0)
  return <Modal title={'山河册　·　' + view.profile.books + ' 图册'} close={close} size="sh-book">
    <div className="sh-tabs">
      {title.map((name, index) => <button key={name} aria-pressed={tab === index} onClick={() => change(index)}>{name}</button>)}
    </div>
    {tab === 0 ? <Research/> : tab === 1 ? <Tasks/> : <Records/>}
  </Modal>
}
