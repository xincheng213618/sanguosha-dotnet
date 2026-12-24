import { requestId } from '../game/decision'
import { request } from '../transport'

export type Effect = { kind:string; amount:number; damageNature:string }
export type DraftSkill = { id:string; name:string; trigger:string; target:string; condition:string;
  conditionValue:number; usesPerTurn:number; optional:boolean; effects:Effect[] }
export type Draft = { id:string; name:string; factionId:string; gender:string; baseHp:number;
  initialHp:number|null; portraitKey:string; skillIds:string[]; customSkills:DraftSkill[]; enabled:boolean }
export type Library = { formatVersion:1; generals:Draft[] }
export type Skill = { id:string; name:string; description:string }
export type Choices = { skills:Skill[]; portraits:{id:string; name:string; factionId:string}[] }
export type Reply = { library:Library; revision:string; skills:Skill[] }
const id = (kind:string) => 'custom:' + kind + '-' + requestId().replaceAll('-','')

export const triggers = {active:'出牌阶段主动使用',turnStart:'回合开始时',playStart:'出牌阶段开始时',playEnd:'出牌阶段结束时',
  turnEnd:'回合结束时',afterDamage:'受到伤害后',afterDealtDamage:'造成伤害后'}
export const targets = {self:'自己',other:'一名其他角色',any:'一名角色'}
export const conditions = {always:'无额外条件',wounded:'已受伤',handEmpty:'没有手牌',hpAtMost:'体力不高于'}
export const effects = {draw:'摸牌',recover:'回复体力',damage:'造成伤害',loseHp:'失去体力'}
export const natures = {normal:'普通',fire:'火焰',thunder:'雷电',cold:'冰冻'}

export function createGeneral(original?:Draft):Draft {
  const key = id('general')
  if (original) return {...structuredClone(original), id:key, name:original.name.slice(0,59)+'·副本',
    customSkills:original.customSkills.map(skill => ({...structuredClone(skill),id:id('skill')}))}
  return {id:key,name:'新武将',factionId:'wei',gender:'male',baseHp:4,initialHp:null,portraitKey:'classic:zhao-yun',
    skillIds:[],customSkills:[],enabled:true}
}
export function createEffect():Effect { return {kind:'draw',amount:1,damageNature:'normal'} }
export function createSkill():DraftSkill {
  return {id:id('skill'),name:'新技能',trigger:'active',target:'self',condition:'always',conditionValue:2,
    usesPerTurn:1,optional:true,effects:[createEffect()]}
}

export const custom = {
  load: () => request<Reply>('custom'),
  choices: () => request<Choices>('custom/choices'),
  preview:(body:unknown) => request<Reply>('custom/preview',{body}),
  save:(body:Library, revision:string) => request<Reply>('custom/save',{body,revision}),
}
