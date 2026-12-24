import { useEffect, useRef, useState } from 'react'
import { ArrowLeft, BookOpen, Copy, Download, FileUp, Heart, LoaderCircle, Plus, RefreshCw, Save, Trash2, X } from 'lucide-react'
import { Modal } from '../Controls'
import { factions, portrait } from '../art'
import { Tick } from '../Modes'
import { saveJson } from '../history'
import type { Profile } from '../preferences'
import { createGeneral, createSkill, custom, type Choices, type Draft, type Library, type Reply } from './model'
import { Select, Count, SkillEditor, SkillPicker } from './SkillEditor'
import './studio.css'

function errorText(error:unknown) { return error instanceof Error ? error.message : '武将库暂时无法读写。' }
const kingdoms = {wei:'魏',shu:'蜀',wu:'吴',qun:'群',jin:'晋',god:'神'}

export function Studio({profile,close}:{profile:Profile;close:()=>void}) {
  const [choices,setChoices] = useState<Choices>()
  const [library,setLibrary] = useState<Library>({formatVersion:1,generals:[]})
  const [saved,setSaved] = useState<Reply>()
  const [current,select] = useState('')
  const [preview,setPreview] = useState<Reply>()
  const [error,setError] = useState('')
  const [message,notify] = useState('')
  const [busy,setBusy] = useState(false)
  const [dialog,open] = useState<'image'|'skill'|'delete'|null>(null)
  const file = useRef<HTMLInputElement>(null)
  const selected = library.generals.find(g => g.id === current) ?? library.generals[0]
  const dirty = !!saved && library !== saved.library
  const left = selected ? 12 - selected.skillIds.length - selected.customSkills.length : 12

  function mayDiscard() { return !dirty || window.confirm('当前武将库还有未保存的修改，确定放弃吗？') }
  function apply(next:Library) {
    setLibrary(next); setPreview(undefined); notify(''); setError('')
  }
  async function refresh() {
    if (!mayDiscard()) return
    setBusy(true); setError('')
    try {
      const [source,result] = await Promise.all([custom.choices(),custom.load()])
      setChoices(source); apply(result.library); setSaved(result); setPreview(result)
    } catch(e) { setError(errorText(e)) }
    finally { setBusy(false) }
  }
  useEffect(() => { void refresh() }, [])
  useEffect(() => {
    if (!dirty) return
    const warn = (e:BeforeUnloadEvent) => { e.preventDefault(); e.returnValue = true }
    const leaving = (e: Event) => {
      if (location.hash !== '#custom' && !window.confirm('当前武将库有未保存的修改，确定离开？')) {
        e.stopImmediatePropagation()
        location.hash = 'custom'
      }
    }
    window.addEventListener('beforeunload',warn)
    window.addEventListener('hashchange',leaving,true)
    return () => { window.removeEventListener('beforeunload',warn); window.removeEventListener('hashchange',leaving,true) }
  }, [dirty])
  function patch(changes:Partial<Draft>) {
    apply({...library,generals:library.generals.map(g => g.id === selected.id ? {...g,...changes}:g)})
  }
  function add(source?:Draft) {
    const next=createGeneral(source)
    apply({...library,generals:[...library.generals,next]});select(next.id)
  }
  useEffect(()=>{
    function shortcuts(event:KeyboardEvent) {
      if (event.isComposing || event.altKey || event.shiftKey || !(event.ctrlKey || event.metaKey)) return
      const key=event.key.toLowerCase()
      if (key!=='s' && key!=='n') return
      event.preventDefault()
      if (event.repeat || busy || !saved || dialog) return
      if (key==='s') { if(dirty) void synchronize(true) }
      else add()
    }
    window.addEventListener('keydown',shortcuts)
    return ()=>window.removeEventListener('keydown',shortcuts)
  })
  async function synchronize(save:boolean) {
    if (!saved || busy) return
    setBusy(true); setError('')
    try {
      const result = save ? await custom.save(library,saved.revision) : await custom.preview(library)
      setPreview(result)
      if (save) { setSaved(result); setLibrary(result.library) }
      notify(save ? '已保存。下一局可在正式身份或界限突破中加入自定义武将。' : '已通过规则校验，技能说明已更新。')
    } catch(e) { setError(errorText(e)) }
    finally { setBusy(false) }
  }
  async function importFile(source:File) {
    if (source.size > 4194304) {setError('请选择不超过 4 MB 的武将库。');return}
    if (!mayDiscard()) return
    setBusy(true)
    try {
      const data = JSON.parse(await source.text())
      if (data?.formatVersion !== 1 || !Array.isArray(data?.generals)) throw new Error('请选择有效的 custom-generals.json。')
      const result = await custom.preview(data)
      apply(result.library);setPreview(result);select('')
      notify('已读入 ' + result.library.generals.length + ' 名武将。保存后会替换当前武将库。')
    } catch(e) { setError(errorText(e)) }
    finally { setBusy(false) }
  }
  return <main className="studio">
    <header className="bar">
      <div className="row"><button className="icon" aria-label="返回大厅" disabled={busy}
        onClick={() => { if (mayDiscard()) close() }}><ArrowLeft/></button><h1>自定义武将</h1></div>
      <div className="tools">
        <span className="studio-status">{busy?'处理中':dirty?'未保存':saved?'已同步':''}</span>
        <button disabled={busy} title="重新载入" aria-label="重新载入" className="icon" onClick={refresh}><RefreshCw/></button>
        <input type="file" ref={file} hidden aria-label="选择武将库" accept="application/json,.json" onChange={e => {
          const source=e.target.files?.[0]; e.target.value=''; if (source) void importFile(source)
        }}/>
        <button className="text-button" disabled={!saved || busy} onClick={() => file.current?.click()}><FileUp/>导入</button>
        <button className="text-button" disabled={!saved} onClick={() => saveJson('custom-generals.json',library)}><Download/>导出</button>
        <button disabled={!dirty || busy} className="primary" aria-keyshortcuts="Control+s Meta+s" title="保存武将库 · Ctrl+S"
          onClick={() => void synchronize(true)}><Save size={17}/>保存武将库</button>
      </div>
    </header>
    {(error || message) && <div className={'studio-note' + (error ? ' issue':'')} role={error?'alert':'status'}>{error || message}</div>}
    <div className="studio-layout">
      <aside>
        <button className="secondary wide" disabled={!saved || busy} onClick={() => add()}><Plus/>新建武将</button>
        <div className="draft-list">{library.generals.map(g => <button key={g.id} aria-pressed={selected.id === g.id}
          onClick={() => select(g.id)}>
          <img src={portrait(g.portraitKey,profile.prefs.skins)} alt=""/>
          <span>{g.name || '未命名武将'}<small>{factions[g.factionId]} · {g.baseHp} 体力 · {g.enabled?'已启用':'已停用'}</small></span>
        </button>)}</div>
      </aside>
      {selected && choices ? <fieldset className="studio-main" disabled={busy} key={selected.id}>
        <div className="draft-top">
          <button className="draft-art" aria-label="选择立绘" onClick={() => open('image')}>
            <img src={portrait(selected.portraitKey,profile.prefs.skins)} alt=""/><span>选择立绘</span>
          </button>
          <div className="draft-info">
            <div className="bar">
              <div className="row"><span className="tag">{factions[selected.factionId]}</span><h2>{selected.name}</h2></div>
              <div className="tools">
                <Tick label="启用" value={selected.enabled} change={enabled => patch({enabled})}/>
                <button className="icon" title="复制武将" aria-label="复制武将" onClick={() => add(selected)}><Copy/></button>
                <button className="icon" title="删除武将" aria-label="删除武将" onClick={() => open('delete')}><Trash2/></button>
              </div>
            </div>
            <div className="studio-fields">
              <label>武将名称<input maxLength={64} value={selected.name} onChange={e => patch({name:e.target.value})}/></label>
              <Select label="势力" options={kingdoms} value={selected.factionId} change={factionId => patch({factionId})}/>
              <Select label="性别" options={{male:'男',female:'女'}} value={selected.gender} change={gender => patch({gender})}/>
            </div>
            <div className="studio-fields"><Heart color="#c76548" fill="#9e3629" size={18}/>
              <Count label="体力上限" value={selected.baseHp} limit={20} change={baseHp => patch({baseHp,
                initialHp:selected.initialHp == null ? null : Math.min(selected.initialHp,baseHp)})}/>
              <Tick label="满体力开局" value={selected.initialHp == null}
                change={full => patch({initialHp:full?null:Math.max(1,selected.baseHp-1)})}/>
              {selected.initialHp != null && <Count label="初始体力" value={selected.initialHp}
                limit={selected.baseHp} change={initialHp => patch({initialHp})}/>}
            </div>
          </div>
        </div>
        <div className="bar draft-actions">
          <h3>技能　{12-left} / 12</h3><div className="tools">
            <button className="text-button" onClick={() => void synchronize(false)}><BookOpen/>校验并预览</button>
            <button className="secondary" onClick={() => open('skill')}>已有技能</button>
            <button className="secondary" disabled={left<=0} onClick={() => patch({customSkills:[...selected.customSkills,createSkill()]})}>自建技能</button>
          </div>
        </div>
        {left===12 && <p className="draft-tip">可组合已有技能，也可以按时机、条件、目标和效果编写新技能。</p>}
        {selected.skillIds.map(id => {
          const skill=choices.skills.find(s=>s.id === id)
          return <div key={id} className="bar assigned"><p><b>{skill?.name ?? id}</b>　{skill?.description}</p>
            <button aria-label={'移除'+(skill?.name ?? id)} className="icon" onClick={() => patch({skillIds:selected.skillIds.filter(i=>i!==id)})}><X/></button></div>
        })}
        {selected.customSkills.map(skill => <SkillEditor key={skill.id} skill={skill}
          summary={preview?.skills.find(s => s.id===skill.id)?.description}
          change={next => patch({customSkills:selected.customSkills.map(s=>s.id===next.id?next:s)})}
          remove={() => patch({customSkills:selected.customSkills.filter(s=>s.id!==skill.id)})}/>)}
      </fieldset> : <section className="studio-empty">
        {busy?<LoaderCircle className="spin"/>:<><h2>{error?'未能读取武将库':'从一位新武将开始'}</h2>
          <p>启用的武将可在单人正式身份、界限突破局选用。联机房间使用公共将池。</p>
          <p>可导入旧版 custom-generals.json，也可以随时导出备份。</p></>}
      </section>}
    </div>
    {dialog==='skill' && choices && <SkillPicker choices={choices.skills} equipped={selected.skillIds} left={left}
      add={id => patch({skillIds:selected.skillIds.includes(id)?selected.skillIds.filter(x=>x!==id):[...selected.skillIds,id]})}
      close={() => open(null)}/>}
    {dialog==='image' && choices && <ImagePicker choices={choices.portraits} profile={profile}
      choose={portraitKey=>{patch({portraitKey});open(null)}} close={()=>open(null)}/>}
    {dialog==='delete' && <Modal title="删除武将" close={()=>open(null)}>
      <p>删除「{selected.name}」和这名武将的自建技能？保存武将库后生效。</p>
      <div className="draft-actions row"><button className="secondary" onClick={()=>open(null)}>取消</button>
        <button className="primary" onClick={() => {
          apply({...library,generals:library.generals.filter(g=>g.id!==selected.id)});select('');open(null)
        }}>确认删除</button></div></Modal>}
  </main>
}

function ImagePicker({ choices, profile, choose, close }: {
  choices:Choices['portraits'];profile:Profile;choose:(id:string)=>void;close:()=>void
}) {
  const [query,search] = useState('')
  const [limit,more] = useState(90)
  const list=choices.filter(p => (p.name+' '+p.id).includes(query.trim()))
  return <Modal title="选择立绘" close={close} size="large">
    <input aria-label="搜索立绘" placeholder="搜索武将名或编号" value={query} onChange={e => {search(e.target.value);more(90)}}/>
    <div className="art-picker">{list.slice(0,limit).map(item =>
      <button key={item.id} title={item.id} onClick={()=>choose(item.id)}><img loading="lazy" alt=""
        src={portrait(item.id,profile.prefs.skins)}/>{item.name}</button>)}</div>
    {limit < list.length && <button className="text-button" onClick={()=>more(limit+90)}>更多立绘</button>}
  </Modal>
}
