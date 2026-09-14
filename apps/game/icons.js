// Original SVG artwork: small, local assets with no external image requests.
const paths={
 rope:'<ellipse cx="29" cy="33" rx="17" ry="13"/><ellipse cx="29" cy="33" rx="11" ry="8"/><path d="M42 24c15 8 11 24 0 26l-7-1M16 23l4-7 8-4 9 1"/>',
 spade:'<path d="m40 10 8 8-6 6-8-8zM38 21 24 36M20 32l12 12-9 8c-6 4-13-3-10-9z"/>',
 lantern:'<path d="M25 16v-5c0-8 14-8 14 0v5M19 21h26l-4-7H23zM23 23l-4 26h26l-4-26M21 50h22M25 25v20m14-20v20"/><path class="icon-flame" d="M32 44c-12-6 1-15 0-22 10 9 8 16 0 22z"/>',
 'tide bell':'<path d="M27 15c-3-12 13-12 10 0M16 43c7-7 3-19 8-25 5-5 13-5 17 1 4 6 0 18 7 24zM13 47h38M28 51c1 7 8 7 9 0"/>',
 crate:'<path d="m10 22 21-11 23 11v28H10zM10 22h44M15 28h34v17H15zM17 28l29 17M46 28 17 45M25 16l17 6"/>',
 sluice:'<path d="M12 11h40v33H12zM20 12v30m12-30v30m12-30v30M8 50q6-7 12 0t12 0 12 0 12 0"/>',
 inscription:'<path d="m15 10 33 3 3 40-40-2zM22 22h19M21 29h21M20 36h17M20 43h23"/>',
 exit:'<path d="M25 53V12l26-5v46M23 53h32M8 32h28m-9-9 9 9-9 9"/>',
 npc:'<circle cx="32" cy="21" r="11"/><path d="M12 53c0-24 40-24 40 0M24 35l8 8 8-8"/>',
 guardian:'<path d="m32 7 20 8-3 25-17 16-17-16-3-25zM32 15v31M24 27h16"/>',
 inspect:'<circle cx="27" cy="27" r="16"/><path d="m39 39 15 15M27 19v16m-8-8h16"/>',
 talk:'<path d="M10 12h44v31H30L17 53V43h-7zM19 23h26M19 32h20"/>',
 attack:'<path d="m46 6 10 2-2 10-28 26-8-8zM10 32l22 22M12 51l9-9M7 54l4 3"/>',
 bag:'<path d="M23 20v-8c0-9 18-9 18 0v8M15 19h34l5 34H10zM22 28h20v14H22zM29 34h6"/>',
 journal:'<path d="M13 10h38v45H13c-9 0-9-10 0-10h38M14 10v35M23 20h18M23 28h18M23 36h12"/>',
};
export function icon(name){const span=document.createElement('span');span.className='item-icon';span.setAttribute('aria-hidden','true');span.innerHTML=`<svg viewBox="0 0 64 64" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round">${paths[name]||paths.npc}</svg>`;return span;}
export const items={rope:{name:'Coiled rope',category:'Tool',text:'A sturdy coil. Useful for reaching, lifting, and improvised stunts. Describe your intention to the DM.'},spade:{name:'Iron spade',category:'Tool',text:'A short-handled spade. The broad blade could clear packed earth or silt.'},lantern:{name:'Oil lantern',category:'Light',text:'A shuttered oil lantern. Its light reveals nearby detail, but cannot pass through stone.'},'tide bell':{name:'The tide bell',category:'Quest item',text:'Bronze, cold to the touch. Taking it has consequences for the river and the village.'}};
