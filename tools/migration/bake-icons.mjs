// Rasterize the prototype's original SVG icons and share its presentation text.
import {createRequire} from 'node:module';
import {mkdirSync,writeFileSync} from 'node:fs';
import {icon,items} from '../../apps/game/icons.js';
const require=createRequire(import.meta.url);
const {createCanvas,loadImage}=require('../../var/art-toolchain/node_modules/@napi-rs/canvas');
globalThis.document={createElement:()=>({setAttribute(){},innerHTML:''})};
mkdirSync('apps/unity/Assets/Resources/UI',{recursive:true});
writeFileSync('apps/unity/Assets/Resources/UI/Items.json',JSON.stringify(items,null,2)+'\n');
for(const id of Object.keys(items)){
 const svg=icon(id).innerHTML.replace('<svg ','<svg xmlns="http://www.w3.org/2000/svg" width="128" height="128" ').replaceAll('currentColor','#e8d6ab');
 const source=await loadImage(Buffer.from(svg));const canvas=createCanvas(128,128);canvas.getContext('2d').drawImage(source,0,0,128,128);
 writeFileSync(`apps/unity/Assets/Resources/Art/item-${id.replaceAll(' ','-')}.png`,canvas.toBuffer('image/png'));
}
console.log('Baked four original inventory icons and item presentation metadata.');
