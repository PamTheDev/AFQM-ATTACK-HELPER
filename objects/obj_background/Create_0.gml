if (!variable_global_exists("default_button_w"))
{
    global.default_button_w = 150;
	global.default_button_h = 42;
}

window_w = window_get_width()
window_h = window_get_height()

window_x = 0;
window_y = 0;
header_h = 30;
footer_h = 76;

button_spacing = 5;
button_w_per_character = 15;

header_buttons = [
    { label: "File", menu: "header_file", include_history: false },
    { label: "Edit", menu: "header_edit", include_history: false },
    { label: "Tools", menu: "header_tools", include_history: false },
    { label: "References", menu: "header_references", include_history: false }
];

// Header buttons use the same definitions, dependencies and callbacks as right-click menus.
scr_context_menu_set_definition({ key: "header_file", inputs: [
    scr_context_menu_placeholder("New mod", 1),
    scr_context_menu_input("Open mod folder", 1, function() { scr_header_open_mod_folder(); }),
    scr_header_recent_attacks_menu(),
    scr_context_menu_placeholder("Preferences", 2),
    scr_context_menu_input("Exit", 3, function()
    {
        if (!scr_header_flush_attack()) return;
        game_end();
    })
] });
scr_context_menu_set_definition({ key: "header_edit", inputs: [
    scr_context_menu_input("Undo", 1, function() { scr_undo_last_action(); }, function()
    {
        return variable_global_exists("timeline") && !is_undefined(global.timeline)
            && variable_global_exists("undo_history") && array_length(global.undo_history) > 0;
    }),
    scr_context_menu_input("Redo", 1, function() { scr_redo_last_action(); }, function()
    {
        return variable_global_exists("timeline") && !is_undefined(global.timeline)
            && variable_global_exists("redo_history") && array_length(global.redo_history) > 0;
    }),
    scr_context_menu_placeholder("Help", 2)
] });
scr_context_menu_set_definition({ key: "header_tools", inputs: [
    scr_context_menu_placeholder("Create Character Data", 1),
    scr_context_menu_placeholder("Create Passive", 1),
    scr_context_menu_placeholder("Create HUD Element", 1),
    scr_context_menu_placeholder("Sound Browser", 2),
    scr_context_menu_placeholder("Image Browser", 2)
] });
scr_context_menu_set_definition({ key: "header_references", inputs: [
    scr_context_menu_placeholder("AFQM Characters", 1),
    scr_context_menu_placeholder("Help", 1)
] });

// Shared by drawing and input so spacing and hit areas always match.
header_button_bounds = function(_index)
{
    var bx = window_x + button_spacing;
    for (var i = 0; i < _index; i++)
        bx += button_w_per_character * string_length(header_buttons[i].label) + button_spacing;
    return { left: bx, top: window_y,
        right: bx + button_w_per_character * string_length(header_buttons[_index].label),
        bottom: window_y + header_h };
};

// Called by the context menu in Begin Step, before other objects process clicks.
handle_header_input = function()
{
    if (!visible || !mouse_check_button_pressed(mb_left)) return;
    if ((variable_global_exists("phase_check_window_open") && global.phase_check_window_open)
        || (variable_global_exists("new_attack_window_open") && global.new_attack_window_open)) return;
    var mx = device_mouse_x_to_gui(0);
    var my = device_mouse_y_to_gui(0);
    for (var i = 0; i < array_length(header_buttons); i++)
    {
        var bounds = header_button_bounds(i);
        if (!point_in_rectangle(mx, my, bounds.left, bounds.top, bounds.right, bounds.bottom)) continue;
        var button = header_buttons[i];
        // Rebuild recent entries when opening File, including attacks opened since Create.
        if (button.menu == "header_file")
            global.context_definitions[$ button.menu].inputs[2] = scr_header_recent_attacks_menu();
        var was_open = global.context_active && global.context_menu == button.menu && global.context_owner == id;
        scr_clear_text_input_focus();
        global.context_click_consumed = true;
        if (was_open) scr_context_menu_close();
        else if (scr_context_menu_open(button.menu, id, button.include_history, true))
        {
            global.context_x = bounds.left;
            global.context_y = bounds.bottom;
        }
        return;
    }
};
