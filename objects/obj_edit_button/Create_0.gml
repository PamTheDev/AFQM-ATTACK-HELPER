parser_check_attempts = 0;
parser_check_max_attempts = 300;

button_w = 230;

can_edit_attack = function()
{
    return !global.loading_sprite_buttons
        && variable_global_exists("selected_attack_gml_path")
        && is_string(global.selected_attack_gml_path)
        && global.selected_attack_gml_path != "";
};
