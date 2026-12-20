window_w = display_get_gui_width();
window_h = display_get_gui_height();
var _old_color = draw_get_color();
var _old_halign = draw_get_halign();
var _old_valign = draw_get_valign();
draw_set_color(make_color_rgb(54, 57, 68));
draw_rectangle(window_x, window_y, window_x + window_w, window_y + header_h, false);

draw_set_color(make_color_rgb(31, 33, 39));
draw_rectangle(window_x, window_y + window_h - footer_h, window_x + window_w, window_y + window_h, false);

draw_set_halign(fa_center);
draw_set_valign(fa_middle);

var _mx = device_mouse_x_to_gui(0);
var _my = device_mouse_y_to_gui(0);
for (var i = 0; i < array_length(header_buttons); i++)
{
    var _button = header_buttons[i];
    var _bounds = header_button_bounds(i);
    var _active = global.context_active && global.context_menu == _button.menu && global.context_owner == id;
    var _hovered = point_in_rectangle(_mx, _my, _bounds.left, _bounds.top, _bounds.right, _bounds.bottom);
    draw_set_color(c_white);
	draw_set_alpha((_active || _hovered) ? 0.17 : 0);
    draw_rectangle(_bounds.left, _bounds.top, _bounds.right, _bounds.bottom, false);
	draw_set_alpha(1);
    draw_set_color(c_white);
    draw_text((_bounds.left + _bounds.right) / 2, (_bounds.top + _bounds.bottom) / 2, _button.label);
}
draw_set_color(_old_color);
draw_set_halign(_old_halign);
draw_set_valign(_old_valign);
