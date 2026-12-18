if (variable_global_exists("selected_attack_gml_path") && global.selected_attack_gml_path == related_gml_path)
	draw_set_colour(merge_colour(c_ltgray,c_yellow, 0.4))
else if (hovered)
    draw_set_color(c_ltgray);
else
    draw_set_color(c_gray);

draw_roundrect(x, y, x + button_width, y + button_height, false);

draw_set_color(c_white);
var old_halign = draw_get_halign();
var old_valign = draw_get_valign();
draw_set_halign(fa_left);
draw_set_valign(fa_middle);
draw_text(x + 12, y + button_height * 0.5, sprite_folder_name);
draw_set_halign(old_halign);
draw_set_valign(old_valign);
if (my_sprite != -1)
{
    draw_sprite(my_sprite, 0, x + 8, y + 8);
}