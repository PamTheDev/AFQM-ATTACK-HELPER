draw_set_color(make_color_rgb(54, 57, 68));
draw_rectangle(window_x, window_y, window_x + window_w, window_y + header_h, false);

draw_set_color(make_color_rgb(31, 33, 39));
draw_rectangle(window_x, window_y + window_h - footer_h, window_x + window_w, window_y + window_h, false);