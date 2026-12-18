
var mx = device_mouse_x_to_gui(0);
var my = device_mouse_y_to_gui(0);

var button_hover = point_in_rectangle(mx, my, x, y, x + button_w, y + global.default_button_h);
var can_edit = can_edit_attack();
draw_set_color(can_edit
    ? (button_hover ? make_color_rgb(67, 151, 105) : make_color_rgb(49, 122, 82))
    : make_color_rgb(53, 61, 58));
draw_roundrect(x, y, x + button_w, y + global.default_button_h, false);
draw_set_color(can_edit ? make_color_rgb(101, 198, 139) : make_color_rgb(78, 86, 82));
draw_roundrect(x, y, x + button_w, y + global.default_button_h, true);
draw_set_halign(fa_center);
draw_set_valign(fa_middle);
draw_set_color(can_edit ? c_white : make_color_rgb(135, 139, 137));
draw_text(x + button_w * 0.5, y + global.default_button_h * 0.5, "Edit");
draw_set_halign(fa_left);
draw_set_valign(fa_top);
draw_set_color(c_white);
