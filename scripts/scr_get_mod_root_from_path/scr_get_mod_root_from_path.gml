// Resolve a selected subfolder using the nearest mod manifest.
function scr_get_mod_root_from_path(_path)
{
    var selected = scr_normalize_folder_path(_path);
    var current = selected;
    while (current != "")
    {
        if (file_exists(current + "mod.json") || file_exists(current + "manifest.toml")) return current;
        var parent = scr_parent_mod_folder(current);
        if (parent == current) break;
        current = parent;
    }
    // Keep legacy folders without manifests working when a child is selected.
    var lower = string_lower(selected);
    var markers = ["/scripts/", "/sprites/", "/code/"];
    for (var i = 0; i < array_length(markers); i++)
    {
        var pos = string_pos(markers[i], lower);
        if (pos > 0) return string_copy(selected, 1, pos);
    }
    return selected;
}

function scr_parent_mod_folder(_path)
{
    _path = scr_normalize_folder_path(_path);
    return filename_path(string_delete(_path, string_length(_path), 1));
}

// A pack without its own manifest uses UMT; legacy Scripts/Sprites remains supported.
function scr_get_mod_format(_path)
{
    return file_exists(scr_get_mod_root_from_path(_path) + "mod.json") ? "Workshop" : "UMT";
}

function scr_mod_subfolders(_folder)
{
    _folder = scr_normalize_folder_path(_folder);
    var result = [];
    var found = file_find_first(_folder + "*", fa_directory);
    while (found != "")
    {
        var full = string_replace_all(found, "\\", "/");
        if (string_pos("/", full) == 0) full = _folder + full;
        var name = scr_get_path_folder_name(full);
        if (name != "." && name != ".." && directory_exists(full)) array_push(result, scr_normalize_folder_path(full));
        found = file_find_next();
    }
    file_find_close();
    return result;
}

function scr_find_mod_sprite(_root, _name)
{
    _root = scr_normalize_folder_path(_root);
    if (directory_exists(_root + _name)) return scr_normalize_folder_path(_root + _name);
    var folders = scr_mod_subfolders(_root);
    for (var i = 0; i < array_length(folders); i++)
    {
        var found = scr_find_mod_sprite(folders[i], _name);
        if (found != "") return found;
    }
    return "";
}

// Use the declared animation, which need not follow the attack filename's order.
function scr_get_attack_sprite_name(_gml_path)
{
    var f = file_text_open_read(_gml_path);
    var result = "spr_" + scr_get_attack_key_from_gml_path(_gml_path);
    while (!file_text_eof(f))
    {
        var line = string_trim(file_text_readln(f));
        var uses_anim_set = scr_starts_with(line, "anim_set(");
        if (!scr_starts_with(line, "anim_sprite") && !uses_anim_set) continue;
        var equal = uses_anim_set ? string_pos("(", line) : string_pos("=", line);
        if (equal <= 0) continue;
        var value = string_trim(string_copy(line, equal + 1, string_length(line)));
        var name = "";
        for (var i = 1; i <= string_length(value); i++)
        {
            var ch = string_char_at(value, i);
            if (string_pos(ch, "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_") == 0) break;
            name += ch;
        }
        if (scr_starts_with(name, "spr_")) { result = name; break; }
    }
    file_text_close(f);
    return result;
}

function scr_resolve_attack_sprite_folder(_gml_path, _name, _fallback)
{
    var owner = scr_get_mod_root_from_path(filename_path(_gml_path));
    var roots = [owner + "sprites/"];
    if (string_lower(roots[0]) != string_lower(scr_normalize_folder_path(_fallback)))
        array_push(roots, _fallback);

    var candidates = [_name];
    if (scr_get_mod_format(owner) == "UMT")
    {
        // UMT exports can use spr_<move>_<character> for spr_<character>_<move>.
        // Use the declaration first so copied attacks can share the same frames.
        var key = scr_get_attack_key_from_gml_path(_gml_path);
        var stem = string_delete(_name, 1, 4);
        var split = string_pos("_", stem);
        if (split > 1)
        {
            var reversed = string_delete(stem, 1, split) + "_" + string_copy(stem, 1, split - 1);
            if (reversed != key) array_push(candidates, "spr_" + reversed);
        }
        if (key != stem) array_push(candidates, "spr_" + key);
        array_push(candidates, "sp_" + key);
    }

    for (var i = 0; i < array_length(candidates); i++)
    {
        for (var j = 0; j < array_length(roots); j++)
        {
            var found = scr_find_mod_sprite(roots[j], candidates[i]);
            if (found != "") return found;
        }
    }
    return scr_normalize_folder_path(_fallback + _name);
}

// Only convert loose images. Never turn existing numbered frame PNGs into sprites.
function scr_collect_mod_images(_root)
{
    _root = scr_normalize_folder_path(_root);
    if (file_exists(_root + "sprite.json")) return [];
    var folder_name = scr_get_path_folder_name(_root);
    if (file_exists(_root + "0000.png") || file_exists(_root + "0001.png") ||
        file_exists(_root + folder_name + "_0.png") || file_exists(_root + folder_name + "_1.png")) return [];
    var result = [];
    var found = file_find_first(_root + "*", 0);
    while (found != "")
    {
        var full = string_replace_all(found, "\\", "/");
        if (string_pos("/", full) == 0) full = _root + full;
        var ext = string_lower(filename_ext(full));
        var name = filename_name(filename_change_ext(full, ""));
        if ((ext == ".gif" || (ext == ".png" && scr_starts_with(name, "spr_"))) && !directory_exists(_root + name)) array_push(result, full);
        found = file_find_next();
    }
    file_find_close();
    var folders = scr_mod_subfolders(_root);
    for (var i = 0; i < array_length(folders); i++) result = array_concat(result, scr_collect_mod_images(folders[i]));
    return result;
}

function scr_new_attack_path(_sprite_path, _attack_name)
{
    var owner = scr_get_mod_root_from_path(_sprite_path);
    if (!file_exists(owner + "mod.json") && !file_exists(owner + "manifest.toml")) owner = scr_normalize_folder_path(global.mod_root);
    if (scr_get_mod_format(owner) == "Workshop")
    {
        var sprite_base = owner + "sprites/";
        if (!scr_starts_with(string_lower(scr_normalize_folder_path(_sprite_path)), string_lower(sprite_base))) return "";
        // Mirror sprites/characters/<character>/ beneath scripts/.
        var relative = string_delete(filename_path(string_delete(scr_normalize_folder_path(_sprite_path), string_length(scr_normalize_folder_path(_sprite_path)), 1)), 1, string_length(owner + "sprites/"));
        return owner + "scripts/" + relative + _attack_name + ".gml";
    }
    if (directory_exists(owner + "Code/")) return owner + "Code/gml_GlobalScript_" + _attack_name + ".gml";
    return owner + "Scripts/gml_GlobalScript_" + _attack_name + ".gml";
}

// New Workshop scripts must be listed by their owning character's data file.
function scr_register_workshop_attack(_gml_path)
{
    var owner = scr_get_mod_root_from_path(filename_path(_gml_path));
    if (scr_get_mod_format(owner) != "Workshop") return true;
    var relative = string_delete(filename_path(_gml_path), 1, string_length(owner + "scripts/"));
    if (!scr_starts_with(relative, "characters/")) return false;
    var character = scr_get_path_folder_name(relative);
    var data_path = owner + "data/characters/" + character + ".json";
    if (!file_exists(data_path)) return false;
    var f = file_text_open_read(data_path);
    var text = "";
    while (!file_text_eof(f)) text += file_text_readln(f) + "\n";
    file_text_close(f);
    var data;
    try { data = json_parse(text); } catch (parse_error) { return false; }
    if (!is_struct(data)) return false;
    if (!variable_struct_exists(data, "scripts")) data.scripts = [];
    if (!is_array(data.scripts)) return false;
    var name = scr_get_attack_key_from_gml_path(_gml_path);
    for (var i = 0; i < array_length(data.scripts); i++) if (data.scripts[i] == name) return true;
    array_push(data.scripts, name);
    var backup = data_path + ".bak";
    if (file_exists(backup)) file_delete(backup);
    if (!file_copy(data_path, backup)) return false;
    var output = buffer_create(1, buffer_grow, 1);
    buffer_write(output, buffer_text, json_stringify(data));
    buffer_save(output, data_path);
    buffer_delete(output);
    return true;
}
