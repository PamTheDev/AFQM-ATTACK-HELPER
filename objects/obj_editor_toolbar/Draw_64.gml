if (room != main_app) exit;
refresh_toolbar_layout();
var old_color = draw_get_color();
var old_alpha = draw_get_alpha();
var _old_halign = draw_get_halign();
var _old_valign = draw_get_valign();
var mx = device_mouse_x_to_gui(0);
var my = device_mouse_y_to_gui(0);
var interactive = !scr_editor_modal_open() && !global.context_active;
draw_set_alpha(1);
draw_set_color(make_color_rgb(43, 46, 56));
draw_rectangle(0, toolbar_y, display_get_gui_width(), toolbar_y + toolbar_h, false);
draw_set_color(make_color_rgb(68, 72, 85));
draw_line(0, toolbar_y + toolbar_h, display_get_gui_width(), toolbar_y + toolbar_h);
for (var i = 0; i < array_length(toolbar_buttons); i++)
{
    var button = toolbar_buttons[i];
    if (i > 0 && button.group != toolbar_buttons[i - 1].group)
    {
        draw_set_color(make_color_rgb(95, 100, 115));
        var divider_x = button.left - group_gap / 2;
        draw_line(divider_x, toolbar_y + padding_y, divider_x, toolbar_y + toolbar_h - padding_y);
    }
    var enabled = interactive && button.enabled();
    var hovered = enabled && point_in_rectangle(mx, my, button.left, button.top, button.left + button_size, button.top + button_size);
    var playing = button.icon == icon_play && global.playing_animation;
    if (hovered || playing)
    {
        draw_set_color(make_color_rgb(hovered ? 68 : 53, hovered ? 76 : 65, hovered ? 94 : 83));
        draw_roundrect_ext(button.left, button.top, button.left + button_size, button.top + button_size, corner_radius, corner_radius, false);
    }
    draw_set_color(enabled ? make_color_rgb(145, 153, 174) : make_color_rgb(75, 79, 91));
    draw_roundrect_ext(button.left, button.top, button.left + button_size, button.top + button_size, corner_radius, corner_radius, true);
    var cx = button.left + button_size / 2;
    var cy = button.top + button_size / 2;
    if (playing)
    {
        // The supplied Play sprite has one frame, so draw the Stop symbol here.
        draw_set_color(enabled ? c_white : c_gray);
        draw_rectangle(cx - 6, cy - 6, cx + 6, cy + 6, false);
    }
    else
    {
        var sx = icon_size / sprite_get_width(button.icon);
        var sy = icon_size / sprite_get_height(button.icon);
        draw_sprite_ext(button.icon, 0,
            cx + (sprite_get_xoffset(button.icon) - sprite_get_width(button.icon) / 2) * sx,
            cy + (sprite_get_yoffset(button.icon) - sprite_get_height(button.icon) / 2) * sy,
            sx, sy, 0, enabled ? c_white : c_gray, enabled ? 1 : 0.4);
    }
}
draw_set_valign(fa_center)
draw_set_halign(fa_right)
draw_text(window_get_width() - padding_x, 46, global.selected_sprite_folder_name);
draw_set_valign(_old_valign)
draw_set_halign(_old_halign)
draw_set_color(old_color);
draw_set_alpha(old_alpha);
