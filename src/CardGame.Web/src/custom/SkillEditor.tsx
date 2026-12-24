import { useState } from 'react'
import { ArrowDown, ArrowUp, Plus, Trash2, X } from 'lucide-react'
import { Modal } from '../Controls'
import { Tick } from '../Modes'
import { conditions, createEffect, effects, natures, targets, triggers, type DraftSkill, type Effect, type Skill } from './model'

export function Select({label,value,options,change}:{
  label:string; value:string; options:Record<string,string>; change:(v:string)=>void
}) {
  return <label>{label}<select aria-label={label} value={value} onChange={e => change(e.target.value)}>
    {Object.entries(options).map(([key,text]) => <option value={key} key={key}>{text}</option>)}
  </select></label>
}

export function Count({label,value,limit,change}:{label:string; value:number; limit:number; change:(v:number)=>void}) {
  return <label>{label}<input type="number" min={1} max={limit} value={value || ''}
    onChange={e => change(Math.min(limit,Math.max(0,Math.trunc(Number(e.target.value)))))}
    onBlur={() => { if (!value) change(1) }}/></label>
}

export function SkillEditor({ skill, change, remove, summary }: {
  skill:DraftSkill; change:(v:DraftSkill)=>void; remove:()=>void; summary?:string
}) {
  const patch = (changes:Partial<DraftSkill>) => change({...skill,...changes})
  function patchEffect(index:number, delta:Partial<Effect>) {
    patch({effects:skill.effects.map((effect,i) => i === index ? {...effect,...delta} : effect)})
  }
  function move(index:number, delta:number) {
    const next = [...skill.effects]
    next.splice(index + delta,0,...next.splice(index,1))
    patch({effects:next})
  }
  return <section className="draft-skill">
    <div className="bar">
      <label>技能名称<input value={skill.name} maxLength={64} onChange={e => patch({name:e.target.value})}/></label>
      <button aria-label="删除自建技能" className="icon" onClick={remove}><Trash2 size={18}/></button>
    </div>
    <div className="studio-fields">
      <Select label="发动时机" options={triggers} value={skill.trigger} change={trigger => patch({trigger})}/>
      <Select label="目标" options={targets} value={skill.target} change={target => patch({target})}/>
      <Select label="发动条件" options={conditions} value={skill.condition} change={condition => patch({condition})}/>
      {skill.condition === 'hpAtMost' && <Count label="体力阈值" value={skill.conditionValue} limit={20} change={conditionValue => patch({conditionValue})}/>}
      <Count label="每回合次数" value={skill.usesPerTurn} limit={10} change={usesPerTurn => patch({usesPerTurn})}/>
      {skill.trigger !== 'active' && <Tick label="可放弃发动" value={skill.optional} change={optional => patch({optional})}/>}
    </div>
    {skill.effects.map((effect,i) => <div className="studio-fields effect-line" key={i}>
      <span>{i+1}</span>
      <Select label="效果" options={effects} value={effect.kind} change={kind => patchEffect(i,{kind})}/>
      <Count label="数值" value={effect.amount} limit={10} change={amount => patchEffect(i,{amount})}/>
      {effect.kind === 'damage' && <Select label="伤害属性" options={natures} value={effect.damageNature}
        change={damageNature => patchEffect(i,{damageNature})}/>}
      <div className="tools">
        <button aria-label="上移效果" className="icon" disabled={!i} onClick={() => move(i,-1)}><ArrowUp/></button>
        <button aria-label="下移效果" className="icon" disabled={i === skill.effects.length-1} onClick={() => move(i,1)}><ArrowDown/></button>
        <button aria-label="移除效果" className="icon" disabled={skill.effects.length<2}
          onClick={() => patch({effects:skill.effects.filter((_,n)=>n!==i)})}><X/></button>
      </div>
    </div>)}
    <button className="text-button" disabled={skill.effects.length>=8} onClick={() => patch({effects:[...skill.effects,createEffect()]})}>
      <Plus size={16}/>追加效果</button>
    {summary && <p>{summary}</p>}
  </section>
}

export function SkillPicker({ choices, equipped, left, add, close }: {
  choices:Skill[]; equipped:string[]; left:number; add:(id:string)=>void; close:()=>void
}) {
  const [query,setQuery] = useState('')
  const [limit,setLimit] = useState(60)
  const q=query.trim().toLowerCase()
  const list=choices.filter(s => !q || (s.name+' '+s.id+' '+s.description).toLowerCase().includes(q))
  return <Modal title="选择已有技能" size="large" close={close}>
    <div className="bar"><input placeholder="按名称、描述或版本搜索" aria-label="搜索技能" value={query}
      onChange={e => {setQuery(e.target.value); setLimit(60)}}/><span>{list.length} 项</span></div>
    <div className="skill-picker">{list.slice(0,limit).map(s => {
      const chosen = equipped.includes(s.id)
      return <button key={s.id} aria-pressed={chosen} disabled={!chosen && left<=0} onClick={() => add(s.id)}>
        <strong>{s.name} <small>{s.id}</small></strong><span>{chosen?'已添加 · 移除':'添加'}</span>
        <p>{s.description}</p></button>
    })}
      {limit < list.length && <button onClick={() => setLimit(limit+60)}>显示更多</button>}
    </div>
    <div className="bar"><small>还能添加 {left} 个技能</small><button className="primary" onClick={close}>完成选择</button></div>
  </Modal>
}
