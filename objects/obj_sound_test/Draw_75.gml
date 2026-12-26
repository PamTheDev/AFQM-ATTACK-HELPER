var start_x = window_x;
var start_y = window_y + 40;

var gui_w = display_get_gui_width();
var gui_h = display_get_gui_height();

var button_w = 125;
var button_s = button_w + 30;

var mx = device_mouse_x_to_gui(0)
var my = device_mouse_y_to_gui(0)

var _folder_names = variable_struct_get_names(folders_list);

// Background
// Dim the room behind the modal.
draw_set_alpha(0.72);
draw_set_color(c_black);
draw_rectangle(0, 0, gui_w, gui_h, false);
draw_set_alpha(1);

// Window, header, and footer.
draw_set_color(make_color_rgb(24, 25, 30));
draw_roundrect(window_x, window_y, window_x + window_w, window_y + window_h, false);
draw_set_color(make_color_rgb(54, 57, 68));
draw_rectangle(window_x, window_y, window_x + window_w, window_y + header_h, false);
draw_set_color(make_color_rgb(31, 33, 39));
draw_rectangle(window_x, window_y + window_h - footer_h, window_x + window_w, window_y + window_h, false);
draw_set_color(make_color_rgb(105, 110, 126));
draw_roundrect(window_x, window_y, window_x + window_w, window_y + window_h, true);

draw_set_halign(fa_left);
draw_set_valign(fa_middle);
draw_set_color(c_white);
draw_text(window_x + 28, window_y + header_h * 0.5, "Sound Browser");


// Folder Buttons
for (var i = 0; i < array_length(_folder_names); i++){
	
	var _mouse_over = (
		mx >= start_x + i * button_s &&
		mx <= start_x + button_w + (i * button_s) &&
		my <= start_y &&
		my >= start_y - button_w
		);
	
	draw_set_colour(c_gray)
	
	if _mouse_over {
		draw_set_colour(merge_colour(c_white, c_gray, 0.5))
	}
	
	draw_rectangle(
		start_x + i * button_s,
		start_y,
		start_x + button_w + (i * button_s),
		start_y - button_w,
		false
		);
	draw_set_colour(c_white)
	draw_text(start_x + i * button_s, start_y + 0, string(_folder_names[i]))
		
}