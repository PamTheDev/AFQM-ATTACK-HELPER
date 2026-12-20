// Runs the actual GML toolbar/actions with a small GameMaker API shim.
// Runner compilation and visual inspection still require GameMaker.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const background = { window_y: 0, header_h: 30 };
const calls = [];
const sandbox = {
    global: { context_active: false, context_click_consumed: false,
        timeline: { total_frames: 5 }, current_timeline_frame: 0 },
    room: 1, main_app: 1, rm_spr_folders: 2, obj_editor_toolbar: 10, obj_background: 11,
    icon_home: 20, icon_new: 21, icon_save: 22, icon_prev: 23, icon_play: 24, icon_next: 25,
    c_white: 0xffffff, c_gray: 0x808080, mb_left: 0, visible: true,
    instance_number: () => 1, instance_destroy: () => { sandbox.destroyed = true; },
    instance_find: () => background, instance_exists: value => value === background,
    variable_global_exists: key => Object.hasOwn(sandbox.global, key),
    is_undefined: value => value === undefined,
    array_length: value => value.length, max: Math.max, min: Math.min,
    clamp: (value, low, high) => Math.max(low, Math.min(high, value)),
    scr_context_menu_init: () => {}, scr_clear_text_input_focus: () => {},
    scr_header_flush_attack: () => true,
    scr_clear_hitbox_selection: () => {}, scr_clear_animation_selection: () => {},
    scr_clear_flag_selection: () => {}, scr_context_menu_close: () => {},
    scr_export_current_attack_gml: () => { sandbox.exports = (sandbox.exports || 0) + 1; },
    window_set_caption: () => {}, room_goto: value => { sandbox.nextRoom = value; },
    device_mouse_x_to_gui: () => sandbox.mx, device_mouse_y_to_gui: () => sandbox.my,
    display_get_gui_width: () => sandbox.guiWidth || 1366,
    mouse_check_button_pressed: () => true,
    point_in_rectangle: (x,y,l,t,r,b) => x >= l && x <= r && y >= t && y <= b,
    draw_get_color: () => 123, draw_get_alpha: () => 0.75,
    draw_set_color: value => calls.push(['color',value]),
    draw_set_alpha: value => calls.push(['alpha',value]),
    make_color_rgb: (...rgb) => rgb.join(','),
    draw_rectangle: (...args) => calls.push(['rectangle',...args]),
    draw_line: (...args) => calls.push(['line',...args]),
    draw_roundrect_ext: (...args) => calls.push(['roundrect',...args]),
    draw_sprite_ext: (...args) => calls.push(['sprite',...args]),
    sprite_get_width: () => 64, sprite_get_height: () => 64,
    sprite_get_xoffset: () => 32, sprite_get_yoffset: () => 32
};
vm.createContext(sandbox);
const run = p => vm.runInContext('(function(){\n' + read(p).replace(/\bexit;/g,'return;') + '\n})()', sandbox);
vm.runInContext(read('scripts/editor_toolbar_tools/editor_toolbar_tools.gml'), sandbox);
// Create assigns instance variables in the shim's global scope.
vm.runInContext(read('objects/obj_editor_toolbar/Create_0.gml').replace(/\bexit;/g,'throw new Error("unexpected destruction");'), sandbox);
assert.deepEqual(Array.from(sandbox.toolbar_buttons, b => b.label),
    ['Home','New','Save','Previous Frame','Play/Stop','Next Frame']);
assert.equal(sandbox.toolbar_buttons[0].top, background.header_h + sandbox.padding_y);
assert.equal(sandbox.toolbar_h - sandbox.button_size, sandbox.padding_y * 2);
assert.equal(sandbox.toolbar_buttons[1].left - sandbox.toolbar_buttons[0].left - sandbox.button_size, sandbox.group_gap);
assert.equal(sandbox.toolbar_buttons[2].left - sandbox.toolbar_buttons[1].left - sandbox.button_size, sandbox.button_gap);
const click = index => {
    sandbox.global.context_click_consumed = false;
    sandbox.mx = sandbox.toolbar_buttons[index].left + 16;
    sandbox.my = sandbox.toolbar_buttons[index].top + 16;
    sandbox.handle_toolbar_input();
};
click(1);
assert.equal(sandbox.global.context_click_consumed, true);
assert.equal(sandbox.exports, undefined); // New is disabled.
click(2);
assert.equal(sandbox.exports, 1);
click(3);
assert.equal(sandbox.global.current_timeline_frame, 0); // Clamp at start.
click(5);
assert.equal(sandbox.global.current_timeline_frame, 1);
sandbox.global.current_timeline_frame = 4;
click(5);
assert.equal(sandbox.global.current_timeline_frame, 4); // Clamp at end.
click(4);
assert.equal(sandbox.global.playing_animation, true);
sandbox.delta_time = 1000000 / 60 + 1;
run('objects/obj_editor_toolbar/Step_0.gml');
assert.equal(sandbox.global.current_timeline_frame, 0); // Playback wraps.
click(4);
assert.equal(sandbox.global.playing_animation, false);
run('objects/obj_editor_toolbar/Step_0.gml');
assert.equal(sandbox.animation_play_timer, 0);
sandbox.global.phase_check_window_open = true;
click(2);
assert.equal(sandbox.exports, 1);
sandbox.global.phase_check_window_open = false;
sandbox.global.context_active = true;
click(2);
assert.equal(sandbox.exports, 1);
sandbox.global.context_active = false;
sandbox.global.context_click_consumed = true;
sandbox.handle_toolbar_input();
assert.equal(sandbox.exports, 1); // Dismissing menus cannot activate the toolbar.
sandbox.global.context_click_consumed = false;
sandbox.mx = 500; sandbox.my = 45;
sandbox.handle_toolbar_input();
assert.equal(sandbox.global.context_click_consumed, true); // Empty toolbar space is protected.
sandbox.guiWidth = 1920;
run('objects/obj_editor_toolbar/Draw_64.gml');
assert.equal(calls.filter(c => c[0] === 'roundrect' && c.at(-1) === true).length, 6);
assert.equal(calls.filter(c => c[0] === 'line' && c[1] === c[3]).length, 2);
assert(calls.some(c => c[0] === 'rectangle' && c[3] === 1920));
assert.deepEqual(calls.slice(-2), [['color',123],['alpha',0.75]]);
sandbox.global.playing_animation = true;
calls.length = 0;
run('objects/obj_editor_toolbar/Draw_64.gml');
assert.equal(calls.filter(c => c[0] === 'sprite').length, 5); // Stop replaces the Play icon.
sandbox.scr_header_flush_attack = () => false;
click(0);
assert.equal(sandbox.nextRoom, undefined); // A failed save retains the editor.
sandbox.scr_header_flush_attack = () => true;
click(0);
assert.equal(sandbox.nextRoom, 2);
assert.equal(sandbox.global.timeline, undefined);
assert.equal(sandbox.global.playing_animation, false);
const resource = p => JSON.parse(read(p).replace(/,\s*([}\]])/g, '$1'));
const room = resource('rooms/main_app/main_app.yy');
const instances = room.layers.flatMap(layer => layer.instances || []);
assert.equal(instances.filter(i => i.objectId.name === 'obj_editor_toolbar').length, 1);
for (const old of ['obj_back_button','obj_save','obj_prev_frame','obj_play_button','obj_next_frame'])
    assert(!instances.some(i => i.objectId.name === old));
assert.deepEqual(new Set(room.instanceCreationOrder.map(i => i.name)), new Set(instances.map(i => i.name)));
assert(instances.find(i => i.objectId.name === 'ref_preview_canvas').y - 48 >= background.header_h + sandbox.toolbar_h);
assert(instances.find(i => i.objectId.name === 'ref_hitbox_panel').y >= background.header_h + sandbox.toolbar_h);
const project = resource('AFQM ATTACK HELPER.yyp');
for (const name of ['obj_editor_toolbar','editor_toolbar_tools'])
    assert(project.resources.some(r => r.id.name === name));
for (const roomName of ['rm_spr_folders','rm_select_folder'])
    assert(!read(`rooms/${roomName}/${roomName}.yy`).includes('obj_editor_toolbar'));
console.log('Passed: toolbar groups, padding, drawing, disabled New, shared actions, frame bounds, playback, menu/modal blocking, Home cleanup, and main_app resources.');
