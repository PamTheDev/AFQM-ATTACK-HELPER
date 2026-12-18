
var mx = device_mouse_x_to_gui(0);
var my = device_mouse_y_to_gui(0);

var button_hover = point_in_rectangle(mx, my, x, y, x + button_w, y + global.default_button_h);
draw_set_color(button_hover ? make_color_rgb(67, 151, 105) : make_color_rgb(47, 100, 70));
draw_roundrect(x, y, x + button_w, y + global.default_button_h, false);
draw_set_color(make_color_rgb(101, 198, 139));
draw_roundrect(x, y, x + button_w, y + global.default_button_h, true);
