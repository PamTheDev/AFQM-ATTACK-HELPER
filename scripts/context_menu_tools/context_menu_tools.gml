function scr_context_menu_init()
{
    if (variable_global_exists("context_definitions")) return;
    global.context_definitions = {};
    global.context_active = false;
    global.context_click_consumed = false;
    global.context_menu = "";
    global.context_items = [];
    global.context_submenu = -1;
    global.context_owner = noone;
    global.context_x = 0;
    global.context_y = 0;
}

// "function" is a GML keyword; this helper stores that exact field safely.
function scr_context_menu_input(_label, _section, _action, _dependence = undefined)
{
    var entry = { label: _label, section: _section, bound_action: is_struct(method_get_self(_action)) };
    entry[$ "function"] = _action;
    if (!is_undefined(_dependence)) entry.dependence = _dependence;
    return entry;
}

// Future menu commands share a disabled dependency, so drawing and input agree.
function scr_context_menu_placeholder(_label, _section)
{
    return scr_context_menu_input(_label, _section, function() {}, function() { return false; });
}

function scr_header_flush_attack()
{
    scr_clear_text_input_focus();
    if (variable_global_exists("attack_json_dirty") && global.attack_json_dirty
        && variable_global_exists("timeline") && !is_undefined(global.timeline))
        return scr_save_current_attack_json();
    return true;
}

function scr_header_open_mod_folder()
{
    var selected = get_directory("Select the mod folder");
    if (selected == "" || !scr_header_flush_attack()) return;
    global.mod_root = scr_get_mod_root_from_path(selected);
    global.quick_load_last_mod_cache = false;
    global.use_cached_sprite_folders = false;
    global.header_pending_recent_attack = undefined;
    room_goto(rm_spr_folders);
}

function scr_header_recent_attacks_init()
{
    if (variable_global_exists("recent_attacks")) return;
    global.recent_attacks = [];
    var path = filename_path(scr_get_last_mod_cache_path()) + "recent_attacks.json";
    if (!file_exists(path)) return;
    try
    {
        var entries = scr_load_json_file(path);
        if (!is_array(entries)) return;
        for (var i = 0; i < min(10, array_length(entries)); i++)
        {
            var entry = entries[i];
            if (!is_struct(entry)) continue;
            var valid = true;
            var fields = ["mod_root", "name", "sprite_name", "sprite_path", "gml_path"];
            for (var k = 0; k < array_length(fields); k++)
                if (!variable_struct_exists(entry, fields[k]) || !is_string(entry[$ fields[k]])) valid = false;
            if (valid) array_push(global.recent_attacks, entry);
        }
    }
    catch (error) { show_debug_message("Could not read recent attacks."); }
}

// Record only successfully loaded attacks, newest first, without duplicate scripts.
function scr_header_remember_attack()
{
    scr_header_recent_attacks_init();
    var entry = {
        mod_root: global.mod_root,
        name: global.selected_attack_name,
        sprite_name: global.selected_sprite_folder_name,
        sprite_path: global.selected_sprite_folder_path,
        gml_path: global.selected_attack_gml_path
    };
    for (var i = array_length(global.recent_attacks) - 1; i >= 0; i--)
        if (string_lower(global.recent_attacks[i].gml_path) == string_lower(entry.gml_path))
            array_delete(global.recent_attacks, i, 1);
    array_insert(global.recent_attacks, 0, entry);
    if (array_length(global.recent_attacks) > 10) array_delete(global.recent_attacks, 10, 1);
    var path = filename_path(scr_get_last_mod_cache_path()) + "recent_attacks.json";
    var file = file_text_open_write(path);
    file_text_write_string(file, json_stringify(global.recent_attacks));
    file_text_close(file);
}

function scr_header_recent_attacks_menu()
{
    scr_header_recent_attacks_init();
    var children = [];
    for (var i = 0; i < array_length(global.recent_attacks); i++)
    {
        var entry = global.recent_attacks[i];
        var label = entry.name + " (" + scr_get_path_folder_name(entry.mod_root) + ")";
        var action = method({ attack: entry }, function()
        {
            if (!scr_header_flush_attack()) return;
            global.header_pending_recent_attack = attack;
            global.mod_root = attack.mod_root;
            global.quick_load_last_mod_cache = false;
            global.use_cached_sprite_folders = false;
            room_goto(rm_spr_folders);
        });
        var enabled = method({ attack: entry }, function()
        {
            return file_exists(attack.gml_path) && directory_exists(attack.mod_root);
        });
        array_push(children, scr_context_menu_input(label, 1, action, enabled));
    }
    if (array_length(children) == 0) array_push(children, scr_context_menu_placeholder("No recent attacks", 1));
    var result = scr_context_menu_input("Recent Attacks >", 1, function() {});
    result.children = children;
    return result;
}

// Once the mod scanner has finished, reuse the existing parser/editor workflow.
function scr_header_resume_recent_attack()
{
    if (!variable_global_exists("header_pending_recent_attack")
        || is_undefined(global.header_pending_recent_attack)) return;
    var entry = global.header_pending_recent_attack;
    global.header_pending_recent_attack = undefined;
    if (!file_exists(entry.gml_path)) return;
    global.selected_sprite_folder_name = entry.sprite_name;
    global.selected_sprite_folder_path = entry.sprite_path;
    global.selected_gml_path = entry.gml_path;
    global.selected_attack_gml_path = entry.gml_path;
    global.selected_attack_name = entry.name;
    with (obj_edit_button) event_user(0);
}

// Register or replace { key: "layer", inputs: [...] } from the owning object.
// Input order is preserved; a section change adds a separator.
function scr_context_menu_set_definition(_definition)
{
    scr_context_menu_init();
    global.context_definitions[$ _definition.key] = _definition;
    if (global.context_active && global.context_menu == _definition.key)
    {
        global.context_items = _definition.inputs;
        if (array_length(global.context_items) == 0) scr_context_menu_close();
    }
}

// The clicked object chooses the key, just like menu_focus. Both callbacks
// run with self bound to _owner and take no arguments.
function scr_context_menu_open(_key, _owner = id, _include_history = true, _ignore_opening_click = false)
{
    scr_context_menu_init();
    if (!instance_exists(_owner)) return false;
    if (!variable_struct_exists(global.context_definitions, _key))
    {
        scr_context_menu_close();
        return false;
    }
    var definition = global.context_definitions[$ _key];
    global.context_menu = _key;
    global.context_items = scr_context_copy_array(definition.inputs);
    if (_include_history && variable_global_exists("timeline") && !is_undefined(global.timeline))
    {
        array_push(global.context_items, scr_context_menu_input("Undo", 99, function() { scr_undo_last_action(); }, function() { return variable_global_exists("undo_history") && array_length(global.undo_history) > 0; }));
        array_push(global.context_items, scr_context_menu_input("Redo", 99, function() { scr_redo_last_action(); }, function() { return variable_global_exists("redo_history") && array_length(global.redo_history) > 0; }));
        array_push(global.context_items, scr_context_menu_input(global.playing_animation ? "Stop" : "Play", 99, function() { global.playing_animation = !global.playing_animation; }));
    }
    global.context_owner = _owner;
    global.context_submenu = -1;
    global.context_x = device_mouse_x_to_gui(0);
    global.context_y = device_mouse_y_to_gui(0);
    global.context_active = array_length(global.context_items) > 0;
    global.context_ignore_opening_click = _ignore_opening_click;
    return global.context_active;
}

function scr_context_menu_close()
{
    global.context_active = false;
    global.context_menu = "";
    global.context_items = [];
    global.context_owner = noone;
}

function scr_context_menu_input_enabled(_input)
{
    if (!instance_exists(global.context_owner)) return false;
    if (!variable_struct_exists(_input, "function")) return false;
    if (!variable_struct_exists(_input, "dependence")) return true;
    var check = _input.dependence;
    if (is_undefined(check)) return true;
    if (is_struct(method_get_self(check))) return check();
    return method(global.context_owner, check)();
}

function scr_context_copy_array(_array)
{
    var result = [];
    for (var i = 0; i < array_length(_array); i++) array_push(result, _array[i]);
    return result;
}
// Shallow copies preserve live key references used by existing undo actions.
function scr_context_capture_timeline()
{
    var result = [];
    var targets = [global.timeline];
    for (var p = 0; p < array_length(global.timeline.phases); p++) array_push(targets, global.timeline.phases[p]);
    for (var t = 0; t < array_length(global.timeline.tracks); t++)
    {
        var track = global.timeline.tracks[t];
        array_push(targets, track);
        for (var k = 0; k < array_length(track.keys); k++)
        {
            var key = track.keys[k];
            array_push(targets, key);
            if (variable_struct_exists(key, "hitbox")) array_push(targets, key.hitbox);
            if (variable_struct_exists(key, "flag")) array_push(targets, key.flag);
        }
    }
    for (var i = 0; i < array_length(targets); i++)
    {
        var target = targets[i];
        var value = {};
        var names = variable_struct_get_names(target);
        for (var n = 0; n < array_length(names); n++)
        {
            var item = target[$ names[n]];
            value[$ names[n]] = is_array(item) ? scr_context_copy_array(item) : item;
        }
        array_push(result, { target: target, value: value });
    }
    return result;
}
function scr_context_restore_timeline(_state)
{
    for (var i = 0; i < array_length(_state); i++)
    {
        var target = _state[i].target;
        var names = variable_struct_get_names(target);
        for (var n = 0; n < array_length(names); n++) variable_struct_remove(target, names[n]);
        names = variable_struct_get_names(_state[i].value);
        for (var n = 0; n < array_length(names); n++)
        {
            var item = _state[i].value[$ names[n]];
            target[$ names[n]] = is_array(item) ? scr_context_copy_array(item) : item;
        }
    }
    scr_clear_hitbox_selection();
    scr_clear_animation_selection();
    scr_clear_flag_selection();
    global.selected_phase_index = -1;
    scr_show_only_text_input_group("default");
    with (obj_timeline) { selected_track = -1; selected_key = -1; }
    global.current_timeline_frame = clamp(global.current_timeline_frame, 0, max(0, global.timeline.total_frames - 1));
    mark_attack_json_dirty();
    scr_save_current_attack_json();
}
function scr_context_edit(_action)
{
    var before = scr_context_capture_timeline();
    _action();
    scr_timeline_refresh_phase_indices(global.timeline);
    scr_recalculate_timeline_total_frames(global.timeline);
    scr_context_record_edit(before);
    mark_attack_json_dirty();
    scr_save_current_attack_json();
}

// Creation helpers already refresh and save; share the same history entry as menu edits.
function scr_context_record_edit(_before)
{
    if (!variable_global_exists("undo_history")) global.undo_history = [];
    global.redo_history = [];
    array_push(global.undo_history, { type: "context_edit", before: _before });
}

function scr_context_find_key(_key)
{
    if (is_undefined(_key) || !variable_global_exists("timeline") || is_undefined(global.timeline)) return undefined;
    for (var t = 0; t < array_length(global.timeline.tracks); t++)
        for (var k = 0; k < array_length(global.timeline.tracks[t].keys); k++)
            if (global.timeline.tracks[t].keys[k] == _key) return { track: global.timeline.tracks[t], index: k };
    return undefined;
}

function scr_context_delete_key(_key)
{
    var location = scr_context_find_key(_key);
    if (is_undefined(location)) return false;
    var before = scr_context_capture_timeline();
    array_delete(location.track.keys, location.index, 1);
    scr_sort_all_timeline_tracks(global.timeline);
    scr_timeline_refresh_phase_indices(global.timeline);
    scr_recalculate_timeline_total_frames(global.timeline);
    // Clear selections whose indices or references may now point at removed data.
    scr_clear_hitbox_selection();
    scr_clear_animation_selection();
    scr_clear_flag_selection();
    global.selected_phase_index = -1;
    with (obj_timeline) { selected_track = -1; selected_key = -1; context_key = undefined; }
    scr_show_only_text_input_group("default");
    global.current_timeline_frame = clamp(global.current_timeline_frame, 0, max(0, global.timeline.total_frames - 1));
    scr_context_record_edit(before);
    mark_attack_json_dirty();
    scr_save_current_attack_json();
    return true;
}

// Capture the clicked key by reference so later selection changes cannot change the target.
function scr_context_delete_key_input(_label, _key)
{
    return scr_context_menu_input(_label, 2,
        method({ target_key: _key }, function() { scr_context_delete_key(target_key); }),
        method({ target_key: _key }, function() { return !is_undefined(scr_context_find_key(target_key)); }));
}

// Empty canvas space targets the displayed animation key and flags at the playhead.
function scr_context_canvas_key_inputs(_timeline, _frame)
{
    var inputs = [];
    var animation_key = undefined;
    var best_start = -1;
    for (var t = 0; t < array_length(_timeline.tracks); t++)
    {
        var track = _timeline.tracks[t];
        for (var k = 0; k < array_length(track.keys); k++)
        {
            var key = track.keys[k];
            if (track.type == "animation" && key.start <= _frame && key.start > best_start)
            {
                animation_key = key;
                best_start = key.start;
            }
            if (track.type == "flag" && key.start <= _frame && _frame < key.start + key.duration)
                array_push(inputs, scr_context_delete_key_input("Delete Flag: " + track.name, key));
        }
    }
    if (!is_undefined(animation_key)) array_insert(inputs, 0, scr_context_delete_key_input("Delete Frame", animation_key));
    return inputs;
}
function scr_redo_last_action()
{
    if (!variable_global_exists("redo_history") || array_length(global.redo_history) == 0) return;
    var index = array_length(global.redo_history) - 1;
    var action = global.redo_history[index];
    array_delete(global.redo_history, index, 1);
    global.history_restoring = true;
    scr_context_restore_timeline(action.redo_state);
    global.history_restoring = false;
    array_push(global.undo_history, action);
}
function scr_context_type_action(_target, _type, _flag)
{
    return method({ target: _target, value: _type, flag: _flag }, function()
    {
        scr_context_edit(method(self, function()
        {
            if (flag)
            {
                scr_apply_flag_type(target, value);
                global.flag_type_submenu_open = value;
            }
            else target.hitboxCreateFunction = value;
        }));
        if (flag) scr_refresh_flag_type_submenu();
        scr_refresh_text_input_group(flag ? "flag" : "hitbox");
    });
}
