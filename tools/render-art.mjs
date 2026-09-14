import {createRequire} from 'node:module';
import {writeFileSync,readFileSync,mkdirSync} from 'node:fs';
import {drawWorld,drawPortrait,drawMenuScene} from '../apps/game/art.js';
import {createCampaign} from '../packages/worldgen/index.ts';
import {publicScene,rememberVisible} from '../packages/scene/visibility.ts';
// Optional external renderer for art QA only. No browser or user save access.
const require=createRequire(import.meta.url);const {createCanvas}=require(process.env.DM_ART_CANVAS_MODULE||'@napi-rs/canvas');
const output=process.argv[2]||'/tmp/dm-art-preview';mkdirSync(output,{recursive:true});globalThis.matchMedia=()=>({matches:false});
const pack=JSON.parse(readFileSync(new URL('../assets/packs/marsh-v1.json',import.meta.url),'utf8'));
const s=createCampaign('art-preview',0);const c=createCanvas(1472,960);drawWorld(c.getContext('2d'),s,pack,0,null);writeFileSync(`${output}/shrine.png`,c.toBuffer('image/png'));
s.player.x=17;s.player.y=8;s.inventory=['lantern'];rememberVisible(s);drawWorld(c.getContext('2d'),publicScene(s),pack,0,'bell');writeFileSync(`${output}/vision.png`,c.toBuffer('image/png'));
const p=createCanvas(640,160),ctx=p.getContext('2d');for(const [i,a] of [s.player,s.companion,{id:'ferryman',appearance:{body:'warm',outfit:'scholar',hair:'short'}},{id:'guardian',appearance:{body:'warm',outfit:'keeper',hair:'short'}}].entries()){ctx.save();ctx.translate(i*160,0);drawPortrait(ctx,a,pack,160,160);ctx.restore();}writeFileSync(`${output}/portraits.png`,p.toBuffer('image/png'));

const menu=createCanvas(960,600);drawMenuScene(menu.getContext('2d'),pack);writeFileSync(`${output}/menu.png`,menu.toBuffer('image/png'));
