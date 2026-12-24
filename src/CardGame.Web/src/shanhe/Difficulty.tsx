import { useEffect, useRef, useState } from 'react'
import { ChevronLeft, ChevronRight, CircleHelp } from 'lucide-react'
import { Modal } from '../Controls'
import { clean, tierLabel, useJourney } from './api'
import type { Selection } from './protocol'

export function DifficultyNotes({ level, close }: { level: number; close: () => void }) {
  const { setup } = useJourney()
  const list = useRef<HTMLDivElement>(null)
  useEffect(() => {
    // The dialog does not participate in layout until showModal runs.
    const frame = requestAnimationFrame(() => {
      const el = list.current!
      const current = el.querySelector<HTMLElement>('[aria-current=true]')
      if (current) el.scrollTop = current.offsetTop - (el.clientHeight - current.clientHeight) / 2
    })
    return () => cancelAnimationFrame(frame)
  }, [level])
  return <Modal title="难度说明" size="sh-ledger sh-level-notes" close={close}>
    <p>每一档都会保留此前难度的效果。当前为{tierLabel(true,level,setup)}。</p>
    <div ref={list} className="sh-ladder" tabIndex={0}>
      {setup.tiers.map(t => <div key={t.sourceId} data-group={t.groupName} aria-current={t.sourceId === level}>
        <b>{t.name}</b><span>{t.description || '基础难度'}</span>
      </div>)}
    </div>
  </Modal>
}

export function Difficulty({ close, change }: { close: () => void; change: (value: Selection) => void }) {
  const { setup, selection } = useJourney()
  const [info, show] = useState(false)
  const [level, choose] = useState(selection.difficulty)
  const edition = setup.editions.find(e => e.id === selection.edition)!
  const tiers = edition.source ? setup.tiers : [1,2,3].map(sourceId => ({
    sourceId, name: tierLabel(false, sourceId, setup), groupName: '本地难度', description: '',
  }))
  const item = tiers.find(t => t.sourceId === level)!
  const groups = [...new Set(tiers.map(t => t.groupName))]
  const row = tiers.filter(t => t.groupName === item.groupName)
  const index = tiers.indexOf(item)
  return <Modal title="选择难度" size="sh-challenge" close={close}>
    <div className="sh-tier-grid">
      <nav>{groups.map(name => <button key={name} aria-pressed={name === item.groupName}
        onClick={() => choose(tiers.find(t => t.groupName === name)!.sourceId)}>{name}</button>)}</nav>
      <section data-group={item.groupName}>
        <div className="sh-tier-name">
          <button disabled={!index} aria-label="降低难度" onClick={() => choose(tiers[index-1].sourceId)}><ChevronLeft/></button>
          <h3>难度 · <b>{item.name}</b></h3>
          <button disabled={index === tiers.length - 1} aria-label="提高难度"
            onClick={() => choose(tiers[index+1].sourceId)}><ChevronRight/></button>
        </div>
        <p>{item.description || (edition.source ? '从第一章开始，击败三章首领。' : clean(edition.name))}</p>
        <div className="sh-tier-levels">{row.map((t,i) =>
          <button key={t.sourceId} aria-label={t.name} aria-pressed={t === item} title={t.description}
            onClick={() => choose(t.sourceId)}>{i+1}</button>)}</div>
        <div className="sh-challenge-reward">
          {edition.source && <button className="sh-all-levels" aria-label="难度说明" onClick={() => show(true)}>
            <CircleHelp size={17}/>{index ? '继承此前难度的效果' : '难度说明'}</button>}
          {setup.completionBooks != null && <span>通关奖励 <i className="sh-tool atlas" aria-hidden="true"/>
            <strong>图册 × {setup.completionBooks}</strong></span>}
        </div>
        <button className="sh-red-button" onClick={() => { change({ ...selection, difficulty: level }); close() }}>确定</button>
      </section>
    </div>
    {info && <DifficultyNotes level={level} close={() => show(false)}/>}
  </Modal>
}
