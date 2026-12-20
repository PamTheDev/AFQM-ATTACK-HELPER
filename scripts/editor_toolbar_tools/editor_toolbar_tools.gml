function scr_editor_modal_open()
{
    return (variable_global_exists("phase_check_window_open") && global.phase_check_window_open)
        || (variable_global_exists("new_attack_window_open") && global.new_attack_window_open);
}

function scr_editor_has_attack()
{
    return variable_global_exists("timeline") && !is_undefined(global.timeline) && global.timeline.total_frames > 0;
}

function scr_editor_step_frame(_direction)
{
    if (scr_editor_modal_open() || !scr_editor_has_attack()) return;
    scr_clear_text_input_focus();
    global.current_timeline_frame = clamp(global.current_timeline_frame + _direction, 0, global.timeline.total_frames - 1);
}

function scr_editor_toggle_playback()
{
    if (scr_editor_modal_open() || !scr_editor_has_attack()) return;
    scr_clear_text_input_focus();
    global.playing_animation = !global.playing_animation;
}

// Uses the playback timer and fps of whichever controller owns this call.
function scr_editor_update_playback()
{
    if (scr_editor_modal_open()) return;
    anim_frame = global.playing_animation ? 1 : 0;
    if (!global.playing_animation || !scr_editor_has_attack())
    {
        animation_play_timer = 0;
        return;
    }
    var frame_time = 1 / max(1, animation_play_fps);
    animation_play_timer += delta_time / 1000000;
    while (animation_play_timer >= frame_time)
    {
        animation_play_timer -= frame_time;
        global.current_timeline_frame += 1;
        if (global.current_timeline_frame >= global.timeline.total_frames) global.current_timeline_frame = 0;
    }
}

function scr_editor_go_home()
{
    if (scr_editor_modal_open() || !scr_header_flush_attack()) return;
    scr_clear_hitbox_selection();
    scr_clear_animation_selection();
    scr_clear_flag_selection();
    global.selected_phase_index = -1;
    global.current_timeline_frame = 0;
    global.playing_animation = false;
    global.undo_history = [];
    global.redo_history = [];
    scr_context_menu_close();
    global.menu_focus = "default";
    global.timeline = undefined;
    global.current_attack_data = undefined;
    global.current_attack_json_path = "";
    global.attack_json_dirty = false;
    global.pending_sprite_folder_name = "";
    global.pending_sprite_folder_path = "";
    global.pending_gml_path = "";
    global.pending_json_path = "";
    global.parser_waiting = false;
    global.parser_process = undefined;
    global.selected_sprite_folder_name = "";
    global.selected_sprite_folder_path = undefined;
    global.selected_gml_path = "";
    global.selected_attack_gml_path = "";
    global.hitbox_creation_state = "";
    global.hitbox_creation_type = undefined;
    global.current_flag_add = "";
    window_set_caption("AFQM ATTACK HELPER");
    global.quick_load_last_mod_cache = true;
    global.use_cached_sprite_folders = false;
    // Preview cleanup releases loaded sprites when the room changes.
    room_goto(rm_spr_folders);
}
