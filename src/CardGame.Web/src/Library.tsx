import { useState } from 'react'
import { ArrowLeft, ArrowRight, Check, Heart } from 'lucide-react'
import { Modal } from './Controls'
import { portrait, skins, factions, roles, rolesInfo } from './art'
import type { GeneralChoice } from './game/protocol'
import type { Profile } from './preferences'

export function ProfilePanel({ profile, close, generals }: { profile: Profile; close: () => void; generals: GeneralChoice[] }) {
  const [name, setName] = useState(profile.prefs.name)
  const [avatar, setAvatar] = useState(profile.prefs.avatar)
  return <Modal title="玩家资料" close={close}>
    <form onSubmit={event => { event.preventDefault(); if (name.trim()) { profile.update({name: name.trim(), avatar}); close() } }}>
      <label className="field">对局昵称<input value={name} autoComplete="off" required maxLength={16} onChange={e => setName(e.target.value)} /></label>
      <h3>本机头像</h3>
      <div className="avatars">{generals.map(g =>
        <button className="portrait" aria-pressed={avatar === g.id} key={g.id} aria-label={g.name} onClick={() => setAvatar(g.id)} type="button">
          <img alt="" src={portrait(g.id, profile.prefs.skins)} />
        </button>)}</div>
      <button className="primary wide" disabled={!name.trim()}>保存</button>
    </form>
  </Modal>
}

export function Library({ generals, profile, close }: { generals: GeneralChoice[]; profile: Profile; close: () => void }) {
  const { prefs, update } = profile
  const [current, select] = useState(generals[0])
  const list = skins(current.id)
  const saved = list.findIndex(s => s.id === prefs.skins[current.id])
  const [index, setIndex] = useState(Math.max(0, saved))
  const skin = list[index]
  const active = index === Math.max(0, saved)
  return <Modal title="武将图鉴" size="large" close={close}>
    <div className="library">
      <div className="showcase">
        <img src={skin?.url ?? portrait(current.id)} alt={current.name}/>
        <div className="skin-stepper">
          <button aria-label="上一张皮肤" disabled={list.length < 2} onClick={() => setIndex((index + list.length - 1) % list.length)}><ArrowLeft /></button>
          <span>{skin?.name.split('*')[0] ?? '经典形象'}<small>{index + 1} / {list.length || 1}</small></span>
          <button aria-label="下一张皮肤" disabled={list.length < 2} onClick={() => setIndex((index + 1) % list.length)}><ArrowRight /></button>
        </div>
      </div>
      <section className="general-copy">
        <div className="general-title"><span className="tag">{factions[current.factionId ?? ''] ?? '群'}</span>
          <h2>{current.name}</h2><Heart fill="currentColor" size={16}/>{current.baseHp}</div>
        {current.skills.map(s => <p key={s.id}><b>{s.name}</b>{s.description}</p>)}
        <button className="secondary" disabled={active || !skin} onClick={() => update({skins:{ ...prefs.skins, [current.id]:skin.id }})}>
          {active ? <><Check size={16}/> 已使用</> : '使用此皮肤'}
        </button>
        <h3>身份场将池 · {generals.length}</h3>
        <div className="avatars">{generals.map(g => <button className="portrait" key={g.id} aria-pressed={current.id === g.id}
          onClick={() => { select(g); setIndex(Math.max(0, skins(g.id).findIndex(s => s.id === prefs.skins[g.id]))) }} title={g.name}>
          <img src={portrait(g.id, prefs.skins)} alt={g.name}/></button>)}</div>
      </section>
    </div>
  </Modal>
}

export function Rules({ close }: { close: () => void }) {
  return <Modal title="身份场规则" close={close}>
    <div className="rules">
      <p>八人局为一主、二忠、四反、一内。五人局为一主、一忠、二反、一内。主公率先行动，其他身份在阵亡后公开。</p>
      {Object.keys(roles).map(role => <div key={role}><b>{roles[role]}</b>{rolesInfo[role]}</div>)}
      <h3>选择牌堆</h3><p>标准牌堆共 108 张。军争牌堆共 160 张，包含火杀、雷杀、铁索连环等牌。</p>
      <h3>操作</h3><p>点亮起的手牌，再选武将。也可以把牌向上拖到武将身上，指向线变为金色后松手。检查目标，再确认出牌。点击头像旁的信息按钮查看技能和装备。</p>
      <h3>快捷键</h3><p>按 1–9 选牌，Enter 确认，Esc 撤销，Ctrl + Enter 结束出牌，空格跳过演出。</p>
    </div>
  </Modal>
}
