// Run with node verification/mod-formats-smoke.cjs [Workshop fixture] [UMT fixture].
// Executes the GML helpers using filesystem-backed GameMaker shims, plus the real converters.
const fs = require('node:fs'), path = require('node:path'), vm = require('node:vm');
const assert = require('node:assert/strict'), {execFileSync} = require('node:child_process');
const root = path.resolve(__dirname, '..');
const temp = path.resolve(root, '../mod-format-fixtures');
fs.mkdirSync(temp, {recursive:true});
const workshop = (process.argv[2] || path.join(temp,'workshop')).replaceAll('\\','/');
const umt = (process.argv[3] || path.join(temp,'umt')).replaceAll('\\','/');
const make = (p,s='') => {fs.mkdirSync(path.dirname(p),{recursive:true});fs.writeFileSync(p,s);};
if(!process.argv[2]) {
 make(workshop+'/mod.json','{"characters":["wizard"]}');
 make(workshop+'/scripts/characters/wizard/dtilt_wizard.gml','var run = true;\nvar prevPhase = attack_phase;\nvar prevFrame = attack_frame;\nanim_sprite = spr_wizard_dtilt;');
 make(workshop+'/sprites/characters/wizard/spr_wizard_dtilt/sprite.json','{"x_origin":110,"y_origin":117.5}');
 make(workshop+'/sprites/characters/wizard/spr_wizard_dtilt/0000.png');
 make(umt+'/A Wizard Mod/manifest.toml','name = "Wizard"');
 make(umt+'/A Wizard Mod/Code/gml_GlobalScript_dtilt_wizard.gml','function dtilt_wizard()\n{\nvar run = true;\nvar prevPhase = attack_phase;\nvar prevFrame = attack_frame;\nanim_sprite = spr_wizard_dtilt;\n}');
 make(umt+'/A Wizard Mod/Sprites/spr_wizard_dtilt.gif');
 make(umt+'/Wizard Objects/manifest.toml','name = "Objects"');
 make(umt+'/Wizard Objects/gml_Object_magic_Create_0.gml','x = 0;');
}
let search=[], index=0, files=new Map(), nextFile=0;
const sandbox={global:{}, undefined, fa_directory:16, buffer_grow:1, buffer_text:1, string:String,
 string_lower:s=>s.toLowerCase(),string_trim:s=>s.trim(),string_length:s=>s.length,
 string_replace_all:(s,a,b)=>s.replaceAll(a,b),string_copy:(s,a,n)=>s.substr(a-1,n),
 string_delete:(s,a,n)=>s.slice(0,a-1)+s.slice(a-1+n),string_char_at:(s,i)=>s[i-1],
 string_pos:(s,v)=>v.indexOf(s)+1, array_length:a=>a.length,array_push:(a,v)=>a.push(v),
 array_concat:(a,b)=>a.concat(b), is_struct:x=>x!==null&&typeof x==='object', is_real:x=>typeof x==='number',
 variable_struct_exists:(s,k)=>Object.hasOwn(s,k), variable_global_exists:k=>Object.hasOwn(sandbox.global,k),is_array:Array.isArray,
 json_stringify:JSON.stringify,file_copy:(a,b)=>{fs.copyFileSync(a,b);return true;},file_delete:p=>fs.unlinkSync(p),
 buffer_create:()=>({}),buffer_write:(b,_,text)=>{b.text=text;},buffer_save:(b,p)=>fs.writeFileSync(p,b.text),buffer_delete:()=>{},
 file_text_open_write:p=>{const id=nextFile++;files.set(id,{path:p});return id;},file_text_write_string:(id,s)=>fs.writeFileSync(files.get(id).path,s),
 directory_exists:p=>fs.existsSync(p)&&fs.statSync(p).isDirectory(),file_exists:p=>fs.existsSync(p)&&fs.statSync(p).isFile(),
 filename_path:p=>p.slice(0,p.lastIndexOf('/')+1),filename_ext:p=>path.extname(p),
 filename_name:p=>path.basename(p),filename_change_ext:(p,e)=>p.slice(0,p.length-path.extname(p).length)+e,
 file_find_first:(mask,flags)=>{const dir=path.dirname(mask); const glob=path.basename(mask);const re=new RegExp('^'+glob.replaceAll('.','\\.').replaceAll('*','.*')+'$','i'); search=fs.existsSync(dir)?fs.readdirSync(dir).filter(n=>re.test(n)&&(flags===16?fs.statSync(dir+'/'+n).isDirectory():fs.statSync(dir+'/'+n).isFile())):[];index=0;return search[index++]||'';},
 file_find_next:()=>search[index++]||'',file_find_close:()=>{search=[];},
 file_text_open_read:p=>{const id=nextFile++;files.set(id,{lines:fs.readFileSync(p,'utf8').replace(/^\uFEFF/,'').split(/\r?\n/),i:0});return id;},
 file_text_eof:id=>files.get(id).i>=files.get(id).lines.length,
 file_text_readln:id=>{const f=files.get(id);return f.lines[f.i++];},file_text_close:id=>files.delete(id),
 show_debug_message:()=>{},chr:String.fromCharCode,json_parse:JSON.parse,
 sprite_add:()=>1,sprite_get_width:()=>300,sprite_get_height:()=>400,sprite_set_offset:(_,x,y)=>{sandbox.offset=[x,y];}
};
vm.createContext(sandbox);
for(const name of ['scr_normalize_folder_path','scr_get_path_folder_name','scr_starts_with','scr_ends_with','scr_get_mod_root_from_path','scr_find_related_attack_gml','scr_load_sprite_folder_frames','scr_save_last_mod_cache','scr_load_last_mod_cache_into_globals','generate_image_name']) {
 const p=path.join(root,'scripts',name,name+'.gml');
 if(fs.existsSync(p)) vm.runInContext(fs.readFileSync(p,'utf8'),sandbox);
}
sandbox.generate_image_name=i=>String(i).padStart(4,'0');
assert.equal(sandbox.scr_get_mod_format(workshop),'Workshop');
assert.equal(sandbox.scr_get_mod_format(umt),'UMT');
assert.equal(sandbox.scr_get_mod_root_from_path(workshop+'/scripts/characters/wizard'),workshop+'/');
assert.equal(sandbox.scr_get_mod_root_from_path(umt+'/A Wizard Mod/Code'),umt+'/A Wizard Mod/');
const wAttacks=sandbox.scr_collect_attack_gmls(workshop+'/scripts').filter(sandbox.scr_is_attack_gml);
const uAttacks=sandbox.scr_collect_attack_gmls(umt).filter(sandbox.scr_is_attack_gml);
assert(wAttacks.length>0);assert(uAttacks.length>0);
for(const [attacks,mod] of [[wAttacks,workshop],[uAttacks,umt]])for(const attack of attacks){
 const key=sandbox.scr_get_attack_key_from_gml_path(attack);assert(key&&!key.startsWith('gml_'));
 const sprite=sandbox.scr_get_attack_sprite_name(attack);
 const folder=sandbox.scr_resolve_attack_sprite_folder(attack,sprite,mod+'/sprites/');
 // Loose UMT GIFs are converted by the loader before resolving folders.
 if(mod===workshop)assert(sandbox.directory_exists(folder),folder);
}
const wFile=wAttacks.find(p=>p.endsWith('/dtilt_wizard.gml'));
const sprite=sandbox.scr_get_attack_sprite_name(wFile);
const spriteFolder=sandbox.scr_resolve_attack_sprite_folder(wFile,sprite,workshop+'/sprites/');
assert.equal(sandbox.scr_new_attack_path(spriteFolder,'test_attack'),workshop+'/scripts/characters/wizard/test_attack.gml');
assert.equal(sandbox.scr_collect_mod_images(workshop+'/sprites').length,0);
assert(sandbox.scr_load_sprite_folder_frames(spriteFolder,sprite));
const metadata=JSON.parse(fs.readFileSync(spriteFolder+'sprite.json','utf8'));
assert.deepEqual(sandbox.offset,[metadata.x_origin,metadata.y_origin]);
// Cache actual resolved paths and re-detect format on quick load.
sandbox.scr_get_last_mod_cache_path=()=>path.join(temp,'cache.json');
assert(sandbox.scr_save_last_mod_cache(workshop,workshop+'/sprites/',[{name:sprite,path:spriteFolder,gml_path:wFile,attack_name:'dtilt_wizard'}]));
assert(sandbox.scr_load_last_mod_cache_into_globals());
assert.equal(sandbox.global.mod_format,'Workshop');
assert.equal(sandbox.global.sprite_folders[0].path,spriteFolder);
// Registration is tested only in a synthetic mod, never in the supplied examples.
const registration=temp.replaceAll('\\','/')+'/registration';
make(registration+'/mod.json','{}');
const characterPath=registration+'/data/characters/wizard.json';
make(characterPath,JSON.stringify({scripts:['existing'],objects:['keep_me'],sprites:{gameplay:['spr_test']}}));
const newPath=registration+'/scripts/characters/wizard/test_attack.gml';
assert(sandbox.scr_register_workshop_attack(newPath));
assert(sandbox.scr_register_workshop_attack(newPath));
const registered=JSON.parse(fs.readFileSync(characterPath,'utf8'));
assert.deepEqual(registered.scripts,['existing','test_attack']);assert.deepEqual(registered.objects,['keep_me']);
assert.deepEqual(registered.sprites,{gameplay:['spr_test']});assert(fs.existsSync(characterPath+'.bak'));
assert.equal(sandbox.scr_register_workshop_attack(registration+'/scripts/characters/missing/test.gml'),false);
const tools=path.join(root,'datafiles/tools');
// Real scripts: body vs declaration, parsing, export, reparse, editor checksum.
if(process.argv[2])for(const [mode,attacks]of [['Workshop',wAttacks],['UMT',uAttacks]]) {
 for(const attack of attacks){
  const json=path.join(temp,'attack.json'),gml=path.join(temp,'attack.gml'),reparsed=path.join(temp,'reparsed.json');
  execFileSync(path.join(tools,'AttackParser.exe'),[attack,json]);
  const data=JSON.parse(fs.readFileSync(json,'utf8'));
  assert.equal(data.name,sandbox.scr_get_attack_key_from_gml_path(attack));assert(data.phases.length>0);
  execFileSync(path.join(tools,'JsonToGmlConverter.exe'),[json,gml,mode]);
  const body=fs.readFileSync(gml,'utf8');
  if(mode==='Workshop'){assert.doesNotMatch(body,/function \w+\(/);assert.doesNotMatch(body,/UnknownEnum/);}
  else {assert.match(body,new RegExp('function '+data.name+'\\('));assert.match(body,/UnknownEnum/);}
  execFileSync(path.join(tools,'AttackParser.exe'),[gml,reparsed]);
  assert.equal(JSON.parse(fs.readFileSync(reparsed,'utf8')).phases.length,data.phases.length);
 }
}
console.log(`Passed: format detection, subfolder roots, ${wAttacks.length} Workshop and ${uAttacks.length} UMT attacks, nested sprites, origins, creation paths, converter roundtrips.`);
