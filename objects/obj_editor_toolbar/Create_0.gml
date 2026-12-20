// Place one instance in main_app. Layout is in GUI coordinates, independent of x/y.
if (room != main_app || instance_number(obj_editor_toolbar) > 1)
{
    instance_destroy();
    exit;
}
scr_context_menu_init();
depth = -9000;
button_size = 24;
icon_size = 24;
button_gap = 6;
group_gap = 20;
padding_x = 10;
padding_y = 5;
corner_radius = 5;
toolbar_y = 30;
toolbar_h = button_size + padding_y * 2;
animation_play_fps = 60;
animation_play_timer = 0;
anim_frame = 0;
if (!variable_global_exists("playing_animation")) global.playing_animation = false;

// Group changes generate a divider automatically; actions also serve the old buttons.
toolbar_buttons = [
    { label: "Home", icon: icon_home, group: 0, action: function() { scr_editor_go_home(); }, enabled: function() { return true; } },
    { label: "New", icon: icon_new, group: 1, action: function() {}, enabled: function() { return false; } },
    { label: "Save", icon: icon_save, group: 1, action: function() { scr_clear_text_input_focus(); scr_export_current_attack_gml(); }, enabled: function() { return scr_editor_has_attack(); } },
    { label: "Previous Frame", icon: icon_prev, group: 2, action: function() { scr_editor_step_frame(-1); }, enabled: function() { return scr_editor_has_attack(); } },
    { label: "Play/Stop", icon: icon_play, group: 2, action: function() { scr_editor_toggle_playback(); }, enabled: function() { return scr_editor_has_attack(); } },
    { label: "Next Frame", icon: icon_next, group: 2, action: function() { scr_editor_step_frame(1); }, enabled: function() { return scr_editor_has_attack(); } },
    { label: "New Frame", icon: icon_new_frame, group: 3, action: function() { scr_add_animation_frame_at_playhead(global.timeline, 0); }, enabled: function() { return scr_editor_has_attack(); } },
    { label: "New Flag", icon: icon_new_flag, group: 3, action: function() { scr_add_flag_at_playhead(global.timeline); }, enabled: function() { return scr_editor_has_attack(); } }
];

refresh_toolbar_layout = function()
{
    var background = instance_find(obj_background, 0);
    toolbar_y = instance_exists(background) ? background.window_y + background.header_h : 30;
    toolbar_h = button_size + padding_y * 2;
    var bx = padding_x;
    for (var i = 0; i < array_length(toolbar_buttons); i++)
    {
        if (i > 0)
            bx += toolbar_buttons[i].group != toolbar_buttons[i - 1].group ? group_gap : button_gap;
        toolbar_buttons[i].left = bx;
        toolbar_buttons[i].top = toolbar_y + padding_y;
        bx += button_size;
    }
};

// Called centrally in Begin Step so toolbar clicks never reach the editor below.
handle_toolbar_input = function()
{
    if (!visible || room != main_app || scr_editor_modal_open()) return;
    if (global.context_active || global.context_click_consumed) return;
    if (!mouse_check_button_pressed(mb_left)) return;
    refresh_toolbar_layout();
    var mx = device_mouse_x_to_gui(0);
    var my = device_mouse_y_to_gui(0);
    if (!point_in_rectangle(mx, my, 0, toolbar_y, display_get_gui_width(), toolbar_y + toolbar_h)) return;
    global.context_click_consumed = true;
    for (var i = 0; i < array_length(toolbar_buttons); i++)
    {
        var button = toolbar_buttons[i];
        if (!point_in_rectangle(mx, my, button.left, button.top, button.left + button_size, button.top + button_size)) continue;
        if (button.enabled()) button.action();
        return;
    }
};
refresh_toolbar_layout();
