// Exercise the GML creation, deletion and menu paths with a small runner API shim.
const fs = require('node:fs'), path = require('node:path'), vm = require('node:vm');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '..');
const source = p => fs.readFileSync(path.join(root, p), 'utf8');
const sandbox = { global: {}, noone: -1, id: 1,
    array_length: a => a.length, array_push: (a,x) => a.push(x),
    array_insert: (a,i,x) => a.splice(i,0,x), array_delete: (a,i,n) => a.splice(i,n),
    is_undefined: x => x === undefined, is_array: Array.isArray, is_struct: x => x !== null && typeof x === 'object',
    variable_global_exists: k => Object.hasOwn(sandbox.global,k),
    variable_struct_exists: (o,k) => Object.hasOwn(o,k), variable_struct_get_names: Object.keys,
    variable_struct_remove: (o,k) => delete o[k], variable_struct_set: (o,k,v) => { o[k] = v; },
    max: Math.max, min: Math.min, round: Math.round, floor: Math.floor, string: String, real: Number,
    clamp: (x,a,b) => Math.max(a,Math.min(b,x)),
    scr_show_only_text_input_group: group => { sandbox.group = group; },
    scr_refresh_text_input_group: () => {}, scr_clear_text_input_focus: () => {},
    show_debug_message: () => {}, mark_attack_json_dirty: () => {},
    scr_save_current_attack_json: () => { sandbox.persisted = JSON.stringify(sandbox.global.timeline); },
    method_get_self: f => f.owner,
    instance_exists: () => true,
    device_mouse_x_to_gui: () => sandbox.mx, device_mouse_y_to_gui: () => sandbox.my,
    point_in_rectangle: (x,y,l,t,r,b) => x >= l && x <= r && y >= t && y <= b,
    mouse_check_button_pressed: button => button === 1,
    mouse_wheel_up: () => false, mouse_wheel_down: () => false,
    keyboard_check: () => false, keyboard_check_pressed: () => false,
    ord: c => c.charCodeAt(0), mb_right: 1, mb_left: 0, mb_middle: 2, vk_control: 17, vk_shift: 16,
    scr_get_hitbox_function_list: () => ['hitbox_create_melee']
};
// Simulate GML's bound instance/struct scope for the callbacks stored in menu rows.
sandbox.method = (owner,fn) => {
    const bound = (...args) => {
        const saved = new Map();
        for (const key of Object.keys(owner)) { saved.set(key,sandbox[key]); sandbox[key] = owner[key]; }
        try { return fn(...args); }
        finally { for (const [key,value] of saved) sandbox[key] = value; }
    };
    bound.owner = owner;
    return bound;
};
vm.createContext(sandbox);
const transform = text => text.replaceAll('[$ ', '[').replace(/\bor\b/g,'||')
    .replace('if (variable_struct_exists(phase, "extend")) && phase.extend', 'if (variable_struct_exists(phase, "extend") && phase.extend)')
    .replace(/with \(obj_timeline\) \{[^}]*\}/g, '');
for (const p of [
    'scripts/context_menu_tools/context_menu_tools.gml',
    'scripts/phase_tools/phase_tools.gml',
    'scripts/select_animation_keys/select_animation_keys.gml',
    'scripts/hitbox_selection_tools/hitbox_selection_tools.gml',
    'scripts/timeline_flag_tools/timeline_flag_tools.gml',
    'scripts/add_hitbox_at_playhead/add_hitbox_at_playhead.gml',
    'scripts/scr_count_hitbox_tracks/scr_count_hitbox_tracks.gml',
    'scripts/scr_get_hitbox_track_number/scr_get_hitbox_track_number.gml',
    'scripts/scr_sort_all_timeline_tracks/scr_sort_all_timeline_tracks.gml',
    'scripts/scr_recalculate_timeline_total_frames/scr_recalculate_timeline_total_frames.gml',
    'scripts/scr_get_active_hitboxes/scr_get_active_hitboxes.gml',
    'scripts/scr_undo_last_action/scr_undo_last_action.gml'
]) vm.runInContext(transform(source(p)), sandbox);
const reset = (tracks = []) => {
    sandbox.global = { current_timeline_frame: 2, playing_animation: false, hitbox_creation_state: '',
        timeline: { total_frames: 10, phases: [{ name:'Phase 0',start:0,duration:10,lasts:9,phase_index:0,flags:[] }], tracks } };
    sandbox.scr_context_menu_init();
    sandbox.scr_clear_hitbox_selection();
    sandbox.scr_clear_animation_selection();
    sandbox.scr_clear_flag_selection();
};
const add = {
    animation: () => sandbox.scr_add_animation_frame_at_playhead(sandbox.global.timeline,3).key,
    hitbox: () => sandbox.scr_add_hitbox_at_playhead(sandbox.global.timeline,0,0,1,1,'hitbox_create_melee'),
    flag: () => sandbox.scr_add_flag_at_playhead(sandbox.global.timeline,'test();')
};
for (const type of Object.keys(add)) for (const existing of [false,true]) {
    reset(existing ? [{type,name:type,keys:[]}] : []);
    const before = JSON.stringify(sandbox.global.timeline);
    const created = add[type]();
    const after = JSON.stringify(sandbox.global.timeline);
    assert.equal(sandbox.global.undo_history.length,1);
    sandbox.scr_undo_last_action();
    assert.equal(JSON.stringify(sandbox.global.timeline),before);
    assert.equal(sandbox.persisted,before);
    sandbox.scr_redo_last_action();
    assert.equal(JSON.stringify(sandbox.global.timeline),after);
    assert.equal(sandbox.scr_context_find_key(created).track.type,type);
    // Delete is undoable, retains the empty track, and clears stale selections.
    const entry = sandbox.scr_context_delete_key_input('Delete',created);
    assert.equal(sandbox.scr_context_menu_input_enabled(entry),true);
    entry.function();
    assert.equal(sandbox.scr_context_find_key(created),undefined);
    assert.equal(sandbox.global.timeline.tracks.length,1);
    assert.equal(sandbox.global.selected_hitbox_key,undefined);
    assert.equal(sandbox.global.selected_animation_key,undefined);
    assert.equal(sandbox.global.selected_flag_key,undefined);
    assert.equal(sandbox.group,'default');
    assert.equal(sandbox.scr_context_menu_input_enabled(entry),false);
    const count = sandbox.global.undo_history.length;
    assert.equal(sandbox.scr_context_delete_key(created),false);
    assert.equal(sandbox.global.undo_history.length,count); // Stale target adds no history.
    sandbox.scr_undo_last_action();
    assert.equal(JSON.stringify(sandbox.global.timeline),after);
    sandbox.scr_redo_last_action();
    assert.equal(sandbox.scr_context_find_key(created),undefined);
    sandbox.scr_undo_last_action(); // Restore deleted key.
    sandbox.scr_undo_last_action(); // Remove addition.
    sandbox.scr_redo_last_action(); // Restore same key reference for earlier edits.
    assert.equal(sandbox.scr_context_find_key(created).track.type,type);
}
// Occupied tracks create a new track, removed by undo as part of the same step.
for (const type of ['hitbox','flag']) {
    reset();
    const first = add[type]();
    const second = add[type]();
    assert.equal(sandbox.global.timeline.tracks.length,2);
    sandbox.scr_undo_last_action();
    assert.equal(sandbox.global.timeline.tracks.length,1);
    assert(sandbox.scr_context_find_key(first));
    assert.equal(sandbox.scr_context_find_key(second),undefined);
    sandbox.scr_redo_last_action();
    assert(sandbox.scr_context_find_key(second));
}
// Replacing an existing animation key records its prior value, without a duplicate key.
reset();
const animation = add.animation();
sandbox.scr_add_animation_frame_at_playhead(sandbox.global.timeline,7);
assert.equal(sandbox.global.timeline.tracks[0].keys.length,1);
sandbox.scr_undo_last_action();
assert.equal(animation.animation_frame,3);
sandbox.scr_redo_last_action();
assert.equal(animation.animation_frame,7);
const historyCount = sandbox.global.undo_history.length;
sandbox.scr_add_animation_frame_at_playhead(sandbox.global.timeline,7);
assert.equal(sandbox.global.undo_history.length,historyCount); // No-op does not fill history.
sandbox.scr_undo_last_action();
sandbox.global.current_timeline_frame = 4;
add.flag();
assert.equal(sandbox.global.redo_history.length,0); // New creation branches history.

// Run actual right-click handlers to verify all timeline key types and canvas menus.
reset();
const frameKey = add.animation(), hitboxKey = add.hitbox(), flagKey = add.flag();
Object.assign(sandbox, { timeline: sandbox.global.timeline, timeline_x:0,timeline_y:0,
    timeline_w:500,timeline_h:300,header_w:100,track_h:28,frame_w:30,scroll_x:0,scroll_y:0,
    phase_label_height:14,phase_bracket_height:14,phase_tag_gap:4,ruler_h:24 });
// The right-click handlers precede the rest of each Step event's drag/resize code.
const runEvent = p => vm.runInContext('(function(){' + transform(source(p).split('if (global.context_active || global.context_click_consumed) exit;')[0]).replace(/\bexit;/g,'return;') + '})()',sandbox);
for (const [index,label,target] of [[0,'Delete Frame',frameKey],[1,'Delete Hitbox',hitboxKey],[2,'Delete Flag',flagKey]]) {
    sandbox.mx = 100 + 2.5 * 30;
    sandbox.my = 36 + 24 + index * 28 + 14;
    runEvent('objects/obj_timeline/Step_0.gml');
    assert.equal(sandbox.global.context_menu,'timeline_key');
    const del = sandbox.global.context_items.find(i => i.label === label);
    assert(del);
    del.function();
    assert.equal(sandbox.scr_context_find_key(target),undefined);
    sandbox.scr_undo_last_action();
}
Object.assign(sandbox, { canvas_x:0,canvas_y:0,canvas_w:500,canvas_h:400,
    preview_origin_x:100,preview_origin_y:100,canvas_pan_x:0,canvas_pan_y:0,canvas_zoom:1,
    hitbox_pixel_scale:64,panning_canvas:false,mx:100,my:100 });
runEvent('objects/obj_preview_canvas/Step_0.gml');
assert.equal(sandbox.global.context_menu,'preview_hitbox');
sandbox.global.context_items.find(i => i.label === 'Delete Hitbox').function();
assert.equal(sandbox.scr_context_find_key(hitboxKey),undefined);
sandbox.scr_undo_last_action();
sandbox.mx = 300; sandbox.my = 300;
runEvent('objects/obj_preview_canvas/Step_0.gml');
assert.equal(sandbox.global.context_menu,'preview_keys');
assert(sandbox.global.context_items.some(i => i.label === 'Delete Frame'));
assert(sandbox.global.context_items.some(i => i.label.startsWith('Delete Flag:')));
sandbox.global.current_timeline_frame = 3;
const laterInputs = sandbox.scr_context_canvas_key_inputs(sandbox.global.timeline,3);
assert(laterInputs.some(i => i.label === 'Delete Frame')); // Displayed frame holds between keys.
assert(!laterInputs.some(i => i.label.startsWith('Delete Flag:'))); // Flags only at their active frame.
console.log('Passed: key additions/deletions, track creation/reuse, undo/redo, animation replacement, no-op/stale targets, selection cleanup, persistence, and timeline/canvas context menus.');
