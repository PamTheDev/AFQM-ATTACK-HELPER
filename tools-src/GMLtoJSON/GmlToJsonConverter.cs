using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AFQM_Attack_Tool
{
    // Extracted GML -> JSON conversion logic so it can be reused from a CLI or other hosts.
    public static class GmlToJsonConverter
    {
        private static readonly string[] PhaseAttackStopStates =
        {
            "idle", "crouching", "walking", "walk_turnaround", "dashing", "running", "run_turnaround", "run_stop",
            "jumpsquat", "aerial", "airdodging", "wavelanding", "rolling", "shielding", "shield_release", "shield_break",
            "parry_press", "parry_stun", "spot_dodging", "hitlag", "hitstun", "tumble", "helpless", "magnetized",
            "flinch", "balloon", "landing_lag", "knockdown", "getup", "tech_rolling", "teching", "tech_wall_jump",
            "ledge_snap", "ledge_hang", "ledge_getup", "ledge_jump", "ledge_roll", "ledge_attack", "ledge_tether",
            "ledge_trump", "wall_cling", "wall_jump", "knocked_out", "star_ko", "screen_ko", "respawning",
            "attacking", "grabbing", "grabbed", "grab_release", "lost", "entrance"
        };

        // Returns true when JSON was written successfully, false otherwise.
        public static bool Convert(string gmlFilePath, string jsonFilePath)
        {
            try
            {
                if (!File.Exists(gmlFilePath))
                {
                    System.Diagnostics.Debug.WriteLine($"GMLtoJSON: source GML not found: {gmlFilePath}");
                    return false;
                }

                string gmlContent = File.ReadAllText(gmlFilePath);
                System.Diagnostics.Debug.WriteLine($"GMLtoJSON: read {gmlFilePath} ({gmlContent.Length} bytes), writing to {jsonFilePath}");

                // Preserve extension segments and empty layers from an unchanged export.
                var editorMatch = Regex.Match(gmlContent, @"\A// AFQM_EDITOR_DATA: ([A-F0-9]{64}):([A-Za-z0-9+/=]+)\r?\n");
                if (editorMatch.Success)
                {
                    string body = gmlContent.Substring(editorMatch.Length).Replace("\r\n", "\n");
                    string digest = System.Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(body)));
                    if (digest == editorMatch.Groups[1].Value)
                    {
                        try
                        {
                            string editorJson = System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String(editorMatch.Groups[2].Value));
                            using var document = JsonDocument.Parse(editorJson);
                            if (document.RootElement.TryGetProperty("editorTimeline", out _) &&
                                document.RootElement.TryGetProperty("phases", out _))
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(jsonFilePath))!);
                                File.WriteAllText(jsonFilePath, editorJson);
                                return true;
                            }
                        }
                        catch (FormatException) { }
                        catch (JsonException) { }
                    }
                }

                string spriteName = ExtractSpriteName(gmlContent, gmlFilePath);

                // Extract the function name (e.g. `bair_pulse`)
                var nameMatch = Regex.Match(gmlContent, @"function\s+([A-Za-z0-9_]+)\s*\(");
                string filename = Path.GetFileNameWithoutExtension(gmlFilePath);
                string name = nameMatch.Success ? nameMatch.Groups[1].Value
                    : Regex.Replace(filename, "^gml_GlobalScript_", "", RegexOptions.IgnoreCase);

                var output = new AttackJson
                {
                    Version = 1,
                    Sprite = spriteName,
                    Name = name,
                    Phases = new List<AttackPhaseJson>()
                };

                // Locate switch(_phase) and extract its body by matching braces
                var switchHeader = Regex.Match(gmlContent, @"switch\s*\(\s*_phase\s*\)", RegexOptions.Multiline);
                string switchBody = null;

                if (switchHeader.Success)
                {
                    int braceOpen = gmlContent.IndexOf('{', switchHeader.Index);
                    if (braceOpen >= 0)
                    {
                        int i = braceOpen + 1;
                        int depth = 1;

                        for (; i < gmlContent.Length; i++)
                        {
                            if (gmlContent[i] == '{')
                            {
                                depth++;
                            }
                            else if (gmlContent[i] == '}')
                            {
                                depth--;
                            }

                            if (depth == 0)
                            {
                                break;
                            }
                        }

                        if (i < gmlContent.Length)
                        {
                            switchBody = gmlContent.Substring(braceOpen + 1, i - braceOpen - 1);
                        }
                    }
                }

                if (!string.IsNullOrEmpty(switchBody))
                {
                    // Find each `case` block inside the switch
                    var caseMatches = Regex.Matches(switchBody, @"case\s+([^:]+):", RegexOptions.Multiline);

                    // Holds the `lasts` value for the upcoming phase.
                    string nextLasts = "0";

                    // Holds the alternate `lasts` value for the upcoming phase when using
                    // attack_frame = attack_connected() ? A : B;
                    string nextOr = "0";

                    for (int ci = 0; ci < caseMatches.Count; ci++)
                    {
                        string caseLabel = caseMatches[ci].Groups[1].Value.Trim();
                        int caseStart = caseMatches[ci].Index + caseMatches[ci].Length;
                        int caseEnd = (ci + 1 < caseMatches.Count) ? caseMatches[ci + 1].Index : switchBody.Length;
                        string caseBlock = switchBody.Substring(caseStart, caseEnd - caseStart);

                        if (caseLabel == "UnknownEnum.Value_m1" || caseLabel == "PHASE.start" || caseLabel == "-1")
                        {
                            var specialLastsMatch = Regex.Match(caseBlock, @"attack_frame\s*=\s*(\d+)");

                            if (specialLastsMatch.Success)
                            {
                                nextLasts = specialLastsMatch.Groups[1].Value;
                                nextOr = "0";
                            }

                            continue;
                        }

                        // For normal cases, the `lasts` and optional `or` for this phase are
                        // whatever was stored by the previous case.
                        string lasts = nextLasts;
                        string phaseOr = nextOr;
                        nextOr = "0";

                        // If this case defines an attack_frame, use it to set the next phase's lasts.
                        // Handle simple numeric assignment or ternary using `attack_connected()`.
                        var setNextMatchNum = Regex.Match(caseBlock, @"attack_frame\s*=\s*(\d+)");

                        if (setNextMatchNum.Success)
                        {
                            nextLasts = setNextMatchNum.Groups[1].Value;
                            nextOr = "0";
                        }
                        else
                        {
                            var ternaryMatch = Regex.Match(caseBlock, @"attack_frame\s*=\s*attack_connected\(\)\s*\?\s*(\d+)\s*:\s*(\d+)");

                            if (ternaryMatch.Success)
                            {
                                nextLasts = ternaryMatch.Groups[1].Value;
                                nextOr = ternaryMatch.Groups[2].Value;
                            }
                            else
                            {
                                nextLasts = "0";
                                nextOr = "0";
                            }
                        }

                        var frames = new List<AttackFrameJson>();

                        // Find all braced if-blocks whose condition contains `attack_frame == X`.
                        // This catches both:
                        //   if (attack_frame == 2) { ... }
                        // and compound checks like:
                        //   if ((charge >= 90 || ...) && attack_frame == 0) { ... }
                        var processedFrames = new HashSet<int>();

                        foreach (var frameBlock in FindAttackFrameIfBlocks(caseBlock))
                        {
                            string ifBlock = frameBlock.BlockText;
                            int frameNumber = frameBlock.FrameNumber;

                            var frameObj = new AttackFrameJson
                            {
                                FrameNumber = frameNumber,
                                Flags = ExtractFrameFlags(ifBlock),
                                Hitboxes = new List<AttackHitboxJson>()
                            };

                            // anim_frame if present
                            var animMatch = Regex.Match(ifBlock, @"anim_frame\s*=\s*(\d+)");

                            if (animMatch.Success && int.TryParse(animMatch.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out int animVal))
                            {
                                frameObj.AnimationFrame = animVal;
                            }

                            // Collect hitbox creations inside this if-block.
                            // This looks for assignments like:
                            //   var _hitbox = hitbox_create_melee(...);
                            //   var _hitbox1 = hitbox_create_magnetbox(...);
                            //   var _hitboxgrab = hitbox_create_grabbox(...);
                            //   _hitbox2 = hitbox_create_grabbox(...);
                            // and captures the exact hitbox variable name plus hitbox_create_* function name.
                            // It still uses balanced-parentheses scanning so arguments may contain
                            // function calls or other nested parentheses.
                            var hitboxMatches = FindHitboxCreateAssignments(ifBlock);
                            int hbIndex = 1;

                            foreach (var hb in hitboxMatches)
                            {
                                string argsText = hb.ArgsText;
                                var args = SplitTopLevelArgs(argsText).Select(s => s.Trim()).ToArray();

                                var hitboxObj = new AttackHitboxJson
                                {
                                    Id = hbIndex,
                                    HitboxCreateFunction = hb.FunctionName
                                };

                                // Map hitbox_create_* args to known fields.
                                // If an arg is not numeric, preserve it in the matching Raw field
                                // instead of silently losing it as 0.
                                // ApplyHitboxArgs is length-safe, so optional args are handled only when present.
                                if (args.Length > 0)
                                {
                                    ApplyHitboxArgs(hitboxObj, args);
                                }

                                // Search for following property assignments to the same hitbox variable
                                // in the remainder of the if-block. This handles _hitbox, _hitbox1,
                                // _hitboxgrab, etc.
                                int hbPosInIf = hb.Index + hb.Length;
                                string remainder = ifBlock.Substring(hbPosInIf);
                                string hitboxVarPattern = Regex.Escape(hb.VariableName);

                                var vfxMatch = Regex.Match(remainder, hitboxVarPattern + @"\.hit_vfx_style\s*=\s*([^;\n]+)");
                                if (vfxMatch.Success)
                                {
                                    hitboxObj.VfxStyle = vfxMatch.Groups[1].Value.Trim();
                                }

                                var sfxMatch = Regex.Match(remainder, hitboxVarPattern + @"\.hit_sfx\s*=\s*([^;\n]+)"); 
                                
                                if (sfxMatch.Success) 
                                { 
                                    // Keep the original GML token/expression. Sound references may
                                    // be asset names (snd_hit_weak), enum values, or numeric IDs, but
                                    // the attack JSON always represents sfx as a string.
                                    hitboxObj.Sfx = sfxMatch.Groups[1].Value.Trim();
                                }
                                

                                frameObj.Hitboxes.Add(hitboxObj);
                                hbIndex++;
                            }

                            frames.Add(frameObj);

                            // Mark this frame as processed to avoid duplicates from other patterns
                            processedFrames.Add(frameNumber);
                        }

                        // Second-pass: capture if-statements where the statement is on the next line
                        // e.g. `if (attack_frame == 6)\n    anim_frame = 1;`
                        var nextLineIfMatches = Regex.Matches(caseBlock, @"if\s*\(\s*attack_frame\s*==\s*(\d+)\s*\)\s*\r?\n\s*([^;{]+);", RegexOptions.Multiline);

                        foreach (Match m in nextLineIfMatches)
                        {
                            int fn = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);

                            if (processedFrames.Contains(fn))
                            {
                                continue;
                            }

                            string stmt = m.Groups[2].Value.Trim();

                            var frameObj = new AttackFrameJson
                            {
                                FrameNumber = fn,
                                Flags = ExtractFrameFlags(stmt),
                                Hitboxes = new List<AttackHitboxJson>()
                            };

                            var animMatch2 = Regex.Match(stmt, @"anim_frame\s*=\s*(\d+)");

                            if (animMatch2.Success && int.TryParse(animMatch2.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out int animV))
                            {
                                frameObj.AnimationFrame = animV;
                            }

                            frames.Add(frameObj);
                            processedFrames.Add(fn);
                        }

                        var phaseObj = new AttackPhaseJson
                        {
                            Lasts = lasts,
                            AttackStopState = ExtractAttackStopState(caseBlock),
                            Flags = ExtractPhaseFlagsFromConditionalCase(caseBlock),
                            Frames = frames
                        };

                        if (phaseOr != "0")
                        {
                            phaseObj.Or = phaseOr;
                        }

                        output.Phases.Add(phaseObj);
                    }
                }

                // Some newer/exported scripts do not use switch(_phase). They use:
                //   switch (attack_phase) { case 0: switch (attack_frame) { ... } }
                // after a separate phase-start switch that assigns attack_frame.
                // If the normal parser found no phases, fall back to that layout.
                if (output.Phases.Count == 0)
                {
                    PopulateFromRuntimePhaseSwitch(gmlContent, output);
                }

                var phaseAttackStopStates = ExtractRuntimePhaseAttackStopStates(gmlContent);

                foreach (var phaseAttackStopState in phaseAttackStopStates)
                {
                    if (phaseAttackStopState.Key >= 0 && phaseAttackStopState.Key < output.Phases.Count)
                    {
                        output.Phases[phaseAttackStopState.Key].AttackStopState = phaseAttackStopState.Value;
                    }
                }

                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                };

                string jsonContent = JsonSerializer.Serialize(output, options);

                // Ensure directory exists for output file
                var outDir = Path.GetDirectoryName(jsonFilePath);

                if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
                {
                    Directory.CreateDirectory(outDir);
                }

                File.WriteAllText(jsonFilePath, jsonContent);
                System.Diagnostics.Debug.WriteLine($"GMLtoJSON: wrote {jsonContent.Length} bytes to {jsonFilePath}");

                return true;
            }
            catch (Exception ex)
            {
                // Log and emit diagnostic JSON so the file is not left empty
                try
                {
                    System.Diagnostics.Debug.WriteLine($"GMLtoJSON failed: {ex}");

                    var err = new Dictionary<string, object>
                    {
                        ["error"] = ex.Message,
                        ["stack"] = ex.StackTrace ?? string.Empty
                    };

                    var errJson = JsonSerializer.Serialize(err, new JsonSerializerOptions
                    {
                        WriteIndented = true
                    });

                    // Attempt to write diagnostic JSON to the target location
                    try
                    {
                        var errDir = Path.GetDirectoryName(jsonFilePath);

                        if (!string.IsNullOrEmpty(errDir) && !Directory.Exists(errDir))
                        {
                            Directory.CreateDirectory(errDir);
                        }

                        File.WriteAllText(jsonFilePath, errJson);
                    }
                    catch
                    {
                        // Best-effort only
                    }
                }
                catch
                {
                    // Best-effort only
                }

                return false;
            }
        }


        private static string ExtractSpriteName(string gmlContent, string gmlFilePath)
        {
            var animSpriteMatch = Regex.Match(
                gmlContent,
                @"\banim_sprite\s*=\s*([A-Za-z_][A-Za-z0-9_]*)\s*;",
                RegexOptions.Multiline);

            if (animSpriteMatch.Success)
            {
                return animSpriteMatch.Groups[1].Value.Trim();
            }

            var animSetMatch = Regex.Match(gmlContent, @"\banim_set\s*\(\s*([A-Za-z_][A-Za-z0-9_]*)\s*,");
            if (animSetMatch.Success) return animSetMatch.Groups[1].Value;

            string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(gmlFilePath);

            const string globalScriptPrefix = "gml_GlobalScript_";
            if (fileNameWithoutExtension.StartsWith(globalScriptPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return "spr_" + fileNameWithoutExtension.Substring(globalScriptPrefix.Length);
            }

            return fileNameWithoutExtension;
        }

        private static void PopulateFromRuntimePhaseSwitch(string gmlContent, AttackJson output)
        {
            var phaseDurations = ExtractRuntimePhaseDurations(gmlContent);
            var phaseSwitches = FindSwitchBlocks(gmlContent, @"attack_phase");

            List<CaseBlock> mainPhaseCases = null;
            int bestFrameCaseCount = 0;

            foreach (var phaseSwitch in phaseSwitches)
            {
                var phaseCases = ExtractTopLevelCaseBlocks(phaseSwitch.BodyText);
                int frameCaseCount = 0;

                foreach (var phaseCase in phaseCases)
                {
                    var frameSwitch = FindSwitchBlocks(phaseCase.BodyText, @"attack_frame").FirstOrDefault();
                    if (frameSwitch != null)
                    {
                        frameCaseCount += ExtractTopLevelCaseBlocks(frameSwitch.BodyText).Count;
                    }
                }

                if (frameCaseCount > bestFrameCaseCount)
                {
                    bestFrameCaseCount = frameCaseCount;
                    mainPhaseCases = phaseCases;
                }
            }

            if (mainPhaseCases == null || bestFrameCaseCount <= 0)
            {
                return;
            }

            foreach (var phaseCase in mainPhaseCases)
            {
                if (!int.TryParse(phaseCase.Label.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int phaseIndex))
                {
                    continue;
                }

                var frameSwitch = FindSwitchBlocks(phaseCase.BodyText, @"attack_frame").FirstOrDefault();
                var frames = new List<AttackFrameJson>();

                if (frameSwitch != null)
                {
                    var frameCases = ExtractTopLevelCaseBlocks(frameSwitch.BodyText);

                    foreach (var frameCase in frameCases)
                    {
                        if (!int.TryParse(frameCase.Label.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int frameNumber))
                        {
                            continue;
                        }

                        frames.Add(BuildFrameFromBlock(frameCase.BodyText, frameNumber));
                    }

                    frames = frames
                        .OrderByDescending(f => f.FrameNumber)
                        .ToList();
                }

                string lasts = phaseDurations.TryGetValue(phaseIndex, out int phaseLasts)
                    ? phaseLasts.ToString(CultureInfo.InvariantCulture)
                    : "0";

                output.Phases.Add(new AttackPhaseJson
                {
                    Lasts = lasts,
                    AttackStopState = ExtractAttackStopState(phaseCase.BodyText),
                    Flags = ExtractPhaseFlags(phaseCase.BodyText, frameSwitch),
                    Frames = frames
                });
            }
        }

        private static Dictionary<int, int> ExtractRuntimePhaseDurations(string gmlContent)
        {
            var durations = new Dictionary<int, int>();
            var phaseSwitches = FindSwitchBlocks(gmlContent, @"attack_phase");

            foreach (var phaseSwitch in phaseSwitches)
            {
                var phaseCases = ExtractTopLevelCaseBlocks(phaseSwitch.BodyText);

                foreach (var phaseCase in phaseCases)
                {
                    if (!int.TryParse(phaseCase.Label.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int phaseIndex))
                    {
                        continue;
                    }

                    // The newer structure initializes each phase with:
                    //   case N:
                    //       attack_frame = X;
                    //       break;
                    // Do not read assignments from a phase switch that also contains nested
                    // switch(attack_frame) frame data; those are the runtime frame handlers.
                    if (FindSwitchBlocks(phaseCase.BodyText, @"attack_frame").Any())
                    {
                        continue;
                    }

                    var lastsMatch = Regex.Match(phaseCase.BodyText, @"\battack_frame\s*=\s*(?:(?:attack_connected\(\)|_extend_phase_connected)\s*\?\s*)?(\d+)\b", RegexOptions.Multiline);
                    if (lastsMatch.Success && int.TryParse(lastsMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int lasts))
                    {
                        durations[phaseIndex] = lasts;
                    }
                }
            }

            return durations;
        }

        private static Dictionary<int, string> ExtractRuntimePhaseAttackStopStates(string gmlContent)
        {
            var states = new Dictionary<int, string>();
            var phaseSwitches = FindSwitchBlocks(gmlContent, @"attack_phase");

            foreach (var phaseSwitch in phaseSwitches)
            {
                var phaseCases = ExtractTopLevelCaseBlocks(phaseSwitch.BodyText);

                foreach (var phaseCase in phaseCases)
                {
                    if (!int.TryParse(phaseCase.Label.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int phaseIndex))
                    {
                        continue;
                    }

                    string stateName = ExtractAttackStopState(phaseCase.BodyText);

                    if (stateName != null)
                    {
                        states[phaseIndex] = stateName;
                    }
                }
            }

            return states;
        }

        private static string ExtractAttackStopState(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                return null;
            }

            var matches = Regex.Matches(
                source,
                @"\battack_stop\s*\(\s*(?:(?:PLAYER_STATE\.([A-Za-z_][A-Za-z0-9_]*))|(?:UnknownEnum\.Value_([A-Za-z0-9_]+))|(-?\d+))\s*\)",
                RegexOptions.Multiline);

            foreach (Match match in matches)
            {
                if (match.Groups[1].Success)
                {
                    string namedState = match.Groups[1].Value;

                    if (PhaseAttackStopStates.Contains(namedState, StringComparer.Ordinal))
                    {
                        return namedState;
                    }

                    continue;
                }

                string numericToken = match.Groups[2].Success
                    ? match.Groups[2].Value
                    : match.Groups[3].Value;

                // GameMaker's placeholder enum spells negative values Value_m1,
                // Value_m2, etc. They do not represent entries in this state list.
                if (numericToken.StartsWith("m", StringComparison.Ordinal))
                {
                    continue;
                }

                if (
                    int.TryParse(numericToken, NumberStyles.Integer, CultureInfo.InvariantCulture, out int stateIndex) &&
                    stateIndex >= 0 &&
                    stateIndex < PhaseAttackStopStates.Length
                )
                {
                    return PhaseAttackStopStates[stateIndex];
                }
            }

            return null;
        }

        private static AttackFrameJson BuildFrameFromBlock(string frameBlock, int frameNumber)
        {
            var frameObj = new AttackFrameJson
            {
                FrameNumber = frameNumber,
                Flags = ExtractFrameFlags(frameBlock),
                Hitboxes = new List<AttackHitboxJson>()
            };

            var animMatch = Regex.Match(frameBlock, @"\banim_frame\s*=\s*(\d+)", RegexOptions.Multiline);
            if (animMatch.Success && int.TryParse(animMatch.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out int animVal))
            {
                frameObj.AnimationFrame = animVal;
            }

            var hitboxMatches = FindHitboxCreateAssignments(frameBlock);
            int hbIndex = 1;

            foreach (var hb in hitboxMatches)
            {
                string argsText = hb.ArgsText;
                var args = SplitTopLevelArgs(argsText).Select(s => s.Trim()).ToArray();

                var hitboxObj = new AttackHitboxJson
                {
                    Id = hbIndex,
                    HitboxCreateFunction = hb.FunctionName
                };

                if (args.Length > 0)
                {
                    ApplyHitboxArgs(hitboxObj, args);
                }

                int hbPosInBlock = hb.Index + hb.Length;
                string remainder = frameBlock.Substring(hbPosInBlock);
                string hitboxVarPattern = Regex.Escape(hb.VariableName);

                var vfxMatch = Regex.Match(remainder, hitboxVarPattern + @"\.hit_vfx_style\s*=\s*([^;\n]+)");
                if (vfxMatch.Success)
                {
                    hitboxObj.VfxStyle = vfxMatch.Groups[1].Value.Trim();
                }

                var sfxMatch = Regex.Match(remainder, hitboxVarPattern + @"\.hit_sfx\s*=\s*([^;\n]+)");
                if (sfxMatch.Success)
                {
                    // Keep sfx as JSON text even when the source expression is numeric.
                    hitboxObj.Sfx = sfxMatch.Groups[1].Value.Trim();
                }

                frameObj.Hitboxes.Add(hitboxObj);
                hbIndex++;
            }

            return frameObj;
        }

        private static List<AttackFlagJson> ExtractFrameFlags(string frameBlock)
        {
            string code = frameBlock;

            foreach (var hitbox in FindHitboxCreateAssignments(frameBlock).Reverse())
            {
                int removeLength = hitbox.Length;
                if (hitbox.Index + removeLength < code.Length && code[hitbox.Index + removeLength] == ';')
                {
                    removeLength++;
                }

                code = code.Remove(hitbox.Index, removeLength);
            }

            code = Regex.Replace(code, @"(?m)^\s*[A-Za-z_][A-Za-z0-9_]*\s*\.\s*(?:hit_vfx_style|hit_sfx)\s*=\s*[^;\r\n]*;\s*", string.Empty);
            code = Regex.Replace(code, @"(?m)^\s*anim_frame\s*=\s*\d+\s*;\s*", string.Empty);
            code = Regex.Replace(code, @"(?m)^\s*break\s*;\s*", string.Empty);
            code = RemoveStandaloneAttackStopCalls(code);
            code = string.Join(Environment.NewLine, code
                .Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim())
                .Where(line => line.Length > 0));

            if (code.Length == 0)
            {
                return null;
            }

            return new List<AttackFlagJson>
            {
                new AttackFlagJson
                {
                    Type = "code",
                    Code = code,
                    Scope = "frame"
                }
            };
        }

        private static List<AttackFlagJson> ExtractPhaseFlags(string phaseCaseBody, SwitchBlock frameSwitch)
        {
            string code = phaseCaseBody;

            // A phase flag is any code directly in the attack_phase case but
            // outside its nested attack_frame switch.
            if (frameSwitch != null)
            {
                int switchLength = frameSwitch.BodyCloseIndex - frameSwitch.HeaderIndex + 1;
                code = code.Remove(frameSwitch.HeaderIndex, switchLength);
            }

            return CreateCodeFlags(RemoveTrailingCaseBreak(code), "phase");
        }

        private static List<AttackFlagJson> ExtractPhaseFlagsFromConditionalCase(string phaseCaseBody)
        {
            string code = phaseCaseBody;
            var frameBlocks = FindAttackFrameIfBlocks(phaseCaseBody).ToList();

            // Older attack layouts use braced `if (attack_frame == N)` blocks
            // instead of a nested switch. Remove those frame-scoped blocks.
            foreach (var frameBlock in frameBlocks.OrderByDescending(block => block.Index))
            {
                code = code.Remove(frameBlock.Index, frameBlock.Length);
            }

            // Remove the equivalent single-statement frame form handled by the
            // parser's second pass.
            code = Regex.Replace(
                code,
                @"if\s*\(\s*attack_frame\s*==\s*\d+\s*\)\s*\r?\n\s*[^;{]+;",
                string.Empty,
                RegexOptions.Multiline);

            // Phase duration setup belongs to the phase model, not its flags.
            code = Regex.Replace(
                code,
                @"(?m)^\s*attack_frame\s*=\s*(?:\d+|attack_connected\(\)\s*\?\s*\d+\s*:\s*\d+)\s*;\s*$",
                string.Empty);

            return CreateCodeFlags(RemoveTrailingCaseBreak(code), "phase");
        }

        private static string RemoveTrailingCaseBreak(string code)
        {
            return Regex.Replace(code, @"\bbreak\s*;\s*$", string.Empty, RegexOptions.Singleline);
        }

        private static List<AttackFlagJson> CreateCodeFlags(string code, string scope)
        {
            code = RemoveStandaloneAttackStopCalls(code);
            code = string.Join(Environment.NewLine, code
                .Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim())
                .Where(line => line.Length > 0));

            if (code.Length == 0)
            {
                return null;
            }

            return new List<AttackFlagJson>
            {
                new AttackFlagJson
                {
                    Type = "code",
                    Code = code,
                    Scope = scope
                }
            };
        }

        private static string RemoveStandaloneAttackStopCalls(string code)
        {
            return Regex.Replace(
                code,
                @"(?m)^[ \t]*attack_stop\s*\([^;\r\n]*\)\s*;[ \t]*(?:\r?\n|$)",
                string.Empty);
        }

        private static List<SwitchBlock> FindSwitchBlocks(string source, string expressionPattern)
        {
            var switches = new List<SwitchBlock>();
            var switchRegex = new Regex(@"\bswitch\s*\(\s*" + expressionPattern + @"\s*\)", RegexOptions.Multiline);
            int searchIndex = 0;

            while (searchIndex < source.Length)
            {
                var match = switchRegex.Match(source, searchIndex);
                if (!match.Success)
                {
                    break;
                }

                int braceOpen = source.IndexOf('{', match.Index);
                if (braceOpen < 0)
                {
                    break;
                }

                int braceClose = FindMatchingCharacter(source, braceOpen, '{', '}');
                if (braceClose < 0)
                {
                    searchIndex = match.Index + match.Length;
                    continue;
                }

                switches.Add(new SwitchBlock
                {
                    HeaderIndex = match.Index,
                    BodyOpenIndex = braceOpen,
                    BodyCloseIndex = braceClose,
                    BodyText = source.Substring(braceOpen + 1, braceClose - braceOpen - 1)
                });

                searchIndex = braceClose + 1;
            }

            return switches;
        }

        private static List<CaseBlock> ExtractTopLevelCaseBlocks(string switchBody)
        {
            var labels = new List<CaseLabel>();
            int braceDepth = 0;
            bool inString = false;
            char stringChar = '\0';
            bool escape = false;

            for (int i = 0; i < switchBody.Length; i++)
            {
                char c = switchBody[i];

                if (inString)
                {
                    if (escape)
                    {
                        escape = false;
                        continue;
                    }

                    if (c == '\\')
                    {
                        escape = true;
                        continue;
                    }

                    if (c == stringChar)
                    {
                        inString = false;
                    }

                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    inString = true;
                    stringChar = c;
                    continue;
                }

                if (braceDepth == 0 && IsWordAt(switchBody, i, "case"))
                {
                    int labelStart = i + 4;
                    int colon = FindTopLevelColon(switchBody, labelStart);

                    if (colon >= 0)
                    {
                        string label = switchBody.Substring(labelStart, colon - labelStart).Trim();

                        labels.Add(new CaseLabel
                        {
                            Label = label,
                            LabelStart = i,
                            BodyStart = colon + 1
                        });

                        i = colon;
                        continue;
                    }
                }

                if (c == '{')
                {
                    braceDepth++;
                }
                else if (c == '}')
                {
                    braceDepth = Math.Max(0, braceDepth - 1);
                }
            }

            var cases = new List<CaseBlock>();

            for (int i = 0; i < labels.Count; i++)
            {
                int bodyStart = labels[i].BodyStart;
                int bodyEnd = (i + 1 < labels.Count) ? labels[i + 1].LabelStart : switchBody.Length;

                cases.Add(new CaseBlock
                {
                    Label = labels[i].Label,
                    BodyText = switchBody.Substring(bodyStart, bodyEnd - bodyStart),
                    Index = labels[i].LabelStart
                });
            }

            return cases;
        }

        private static int FindTopLevelColon(string source, int startIndex)
        {
            bool inString = false;
            char stringChar = '\0';
            bool escape = false;
            int parenDepth = 0;
            int bracketDepth = 0;

            for (int i = startIndex; i < source.Length; i++)
            {
                char c = source[i];

                if (inString)
                {
                    if (escape)
                    {
                        escape = false;
                        continue;
                    }

                    if (c == '\\')
                    {
                        escape = true;
                        continue;
                    }

                    if (c == stringChar)
                    {
                        inString = false;
                    }

                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    inString = true;
                    stringChar = c;
                    continue;
                }

                if (c == '(')
                {
                    parenDepth++;
                }
                else if (c == ')')
                {
                    parenDepth = Math.Max(0, parenDepth - 1);
                }
                else if (c == '[')
                {
                    bracketDepth++;
                }
                else if (c == ']')
                {
                    bracketDepth = Math.Max(0, bracketDepth - 1);
                }
                else if (c == ':' && parenDepth == 0 && bracketDepth == 0)
                {
                    return i;
                }
                else if (c == '{' || c == '}')
                {
                    return -1;
                }
            }

            return -1;
        }

        private static bool IsWordAt(string source, int index, string word)
        {
            if (index < 0 || index + word.Length > source.Length)
            {
                return false;
            }

            if (!string.Equals(source.Substring(index, word.Length), word, StringComparison.Ordinal))
            {
                return false;
            }

            bool beforeOk = index == 0 || !IsIdentifierCharacter(source[index - 1]);
            bool afterOk = index + word.Length >= source.Length || !IsIdentifierCharacter(source[index + word.Length]);

            return beforeOk && afterOk;
        }

        private static bool IsIdentifierCharacter(char c)
        {
            return char.IsLetterOrDigit(c) || c == '_';
        }

        private static IEnumerable<AttackFrameIfBlock> FindAttackFrameIfBlocks(string caseBlock)
        {
            var ifRegex = new Regex(@"\bif\s*\(", RegexOptions.Multiline);
            int searchIndex = 0;

            while (searchIndex < caseBlock.Length)
            {
                Match ifMatch = ifRegex.Match(caseBlock, searchIndex);
                if (!ifMatch.Success)
                {
                    yield break;
                }

                int parenOpen = caseBlock.IndexOf('(', ifMatch.Index);
                if (parenOpen < 0)
                {
                    yield break;
                }

                int parenClose = FindMatchingCharacter(caseBlock, parenOpen, '(', ')');
                if (parenClose < 0)
                {
                    searchIndex = ifMatch.Index + ifMatch.Length;
                    continue;
                }

                string condition = caseBlock.Substring(parenOpen + 1, parenClose - parenOpen - 1);
                var frameMatch = Regex.Match(condition, @"\battack_frame\s*==\s*(\d+)\b");

                int braceOpen = SkipWhitespace(caseBlock, parenClose + 1);

                if (frameMatch.Success &&
                    braceOpen < caseBlock.Length &&
                    caseBlock[braceOpen] == '{')
                {
                    int braceClose = FindMatchingCharacter(caseBlock, braceOpen, '{', '}');

                    if (braceClose >= 0)
                    {
                        int frameNumber = int.Parse(frameMatch.Groups[1].Value, CultureInfo.InvariantCulture);
                        string blockText = caseBlock.Substring(braceOpen + 1, braceClose - braceOpen - 1);

                        yield return new AttackFrameIfBlock
                        {
                            FrameNumber = frameNumber,
                            BlockText = blockText,
                            Index = ifMatch.Index,
                            Length = braceClose - ifMatch.Index + 1
                        };

                        searchIndex = braceClose + 1;
                        continue;
                    }
                }

                searchIndex = parenClose + 1;
            }
        }

        private static IEnumerable<FunctionCallMatch> FindHitboxCreateAssignments(string source)
        {
            // Match the assignment form used by the game's attack scripts:
            //   var _hitbox = hitbox_create_something(...)
            //   var _hitbox1 = hitbox_create_something(...)
            //   var _hitboxgrab = hitbox_create_something(...)
            //   _hitbox2 = hitbox_create_something(...)
            //   var hitbox1 = hitbox_create_something(...)
            //   hitbox2 = hitbox_create_something(...)
            // The variable name and function name are captured so the JSON can preserve
            // whether it was hitbox_create_melee, hitbox_create_magnetbox,
            // hitbox_create_grabbox, etc.
            var callRegex = new Regex(
                @"\b(?:var\s+)?([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(hitbox_create_[A-Za-z0-9_]+)\s*\(",
                RegexOptions.Multiline);

            int searchIndex = 0;

            while (searchIndex < source.Length)
            {
                Match match = callRegex.Match(source, searchIndex);
                if (!match.Success)
                {
                    yield break;
                }

                int parenOpen = source.IndexOf('(', match.Index);
                if (parenOpen < 0)
                {
                    yield break;
                }

                int parenClose = FindMatchingCharacter(source, parenOpen, '(', ')');
                if (parenClose < 0)
                {
                    searchIndex = match.Index + match.Length;
                    continue;
                }

                yield return new FunctionCallMatch
                {
                    Index = match.Index,
                    Length = parenClose - match.Index + 1,
                    VariableName = match.Groups[1].Value.Trim(),
                    FunctionName = match.Groups[2].Value.Trim(),
                    ArgsText = source.Substring(parenOpen + 1, parenClose - parenOpen - 1)
                };

                searchIndex = parenClose + 1;
            }
        }

        private static int SkipWhitespace(string source, int index)
        {
            while (index < source.Length && char.IsWhiteSpace(source[index]))
            {
                index++;
            }

            return index;
        }

        private static int FindMatchingCharacter(string source, int openIndex, char openChar, char closeChar)
        {
            if (openIndex < 0 || openIndex >= source.Length || source[openIndex] != openChar)
            {
                return -1;
            }

            int depth = 1;
            bool inString = false;
            char stringChar = '\0';
            bool escape = false;

            for (int i = openIndex + 1; i < source.Length; i++)
            {
                char c = source[i];

                if (inString)
                {
                    if (escape)
                    {
                        escape = false;
                        continue;
                    }

                    if (c == '\\')
                    {
                        escape = true;
                        continue;
                    }

                    if (c == stringChar)
                    {
                        inString = false;
                    }

                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    inString = true;
                    stringChar = c;
                    continue;
                }

                if (c == openChar)
                {
                    depth++;
                }
                else if (c == closeChar)
                {
                    depth--;

                    if (depth == 0)
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        private static List<string> SplitTopLevelArgs(string argsText)
        {
            var args = new List<string>();
            int start = 0;
            int parenDepth = 0;
            int bracketDepth = 0;
            int braceDepth = 0;
            bool inString = false;
            char stringChar = '\0';
            bool escape = false;

            for (int i = 0; i < argsText.Length; i++)
            {
                char c = argsText[i];

                if (inString)
                {
                    if (escape)
                    {
                        escape = false;
                        continue;
                    }

                    if (c == '\\')
                    {
                        escape = true;
                        continue;
                    }

                    if (c == stringChar)
                    {
                        inString = false;
                    }

                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    inString = true;
                    stringChar = c;
                    continue;
                }

                switch (c)
                {
                    case '(':
                        parenDepth++;
                        break;

                    case ')':
                        parenDepth--;
                        break;

                    case '[':
                        bracketDepth++;
                        break;

                    case ']':
                        bracketDepth--;
                        break;

                    case '{':
                        braceDepth++;
                        break;

                    case '}':
                        braceDepth--;
                        break;

                    case ',':
                        if (parenDepth == 0 && bracketDepth == 0 && braceDepth == 0)
                        {
                            args.Add(argsText.Substring(start, i - start));
                            start = i + 1;
                        }
                        break;
                }
            }

            if (start <= argsText.Length)
            {
                args.Add(argsText.Substring(start));
            }

            return args;
        }

        private static void ApplyHitboxArgs(AttackHitboxJson hitboxObj, string[] args)
        {
            if (args.Length > 0)
            {
                SetDoubleArg(args[0], v => hitboxObj.X = v, raw => hitboxObj.XRaw = raw);
            }

            if (args.Length > 1)
            {
                SetDoubleArg(args[1], v => hitboxObj.Y = v, raw => hitboxObj.YRaw = raw);
            }

            if (args.Length > 2)
            {
                SetDoubleArg(args[2], v => hitboxObj.XScale = v, raw => hitboxObj.XScaleRaw = raw);
            }

            if (args.Length > 3)
            {
                SetDoubleArg(args[3], v => hitboxObj.YScale = v, raw => hitboxObj.YScaleRaw = raw);
            }

            if (args.Length > 4)
            {
                SetDoubleArg(args[4], v => hitboxObj.Damage = v, raw => hitboxObj.DamageRaw = raw);
            }

            if (args.Length > 5)
            {
                SetDoubleArg(args[5], v => hitboxObj.BaseKnockback = v, raw => hitboxObj.BaseKnockbackRaw = raw);
            }

            if (args.Length > 6)
            {
                SetDoubleArg(args[6], v => hitboxObj.KnockbackScale = v, raw => hitboxObj.KnockbackScaleRaw = raw);
            }

            if (args.Length > 7)
            {
                SetDoubleArg(args[7], v => hitboxObj.Hitlag = v, raw => hitboxObj.HitlagRaw = raw);
            }

            if (args.Length > 8)
            {
                SetIntArg(args[8], v => hitboxObj.Angle = v, raw => hitboxObj.AngleRaw = raw);
            }

            

            // Optional 10th argument: hitbox lasts/duration.
            if (args.Length > 9)
            {
                SetIntArg(args[9], v => hitboxObj.Lasts = v, raw => hitboxObj.LastsRaw = raw);
            }

            // Optional 12th argument: hitbox group. Argument 11 is the
            // hitbox enum/value currently represented as arg10 in JSON.
            if (args.Length > 11)
            {
                SetIntArg(args[11], v => hitboxObj.Group = v, raw => hitboxObj.GroupRaw = raw);
            }
        }

        private static void SetDoubleArg(string arg, Action<double> setValue, Action<string> setRaw)
        {
            if (TryParseDoubleInvariant(arg, out double value))
            {
                setValue(value);
            }
            else
            {
                setValue(0);
                setRaw(arg.Trim());
            }
        }

        private static void SetIntArg(string arg, Action<int> setValue, Action<string> setRaw)
        {
            if (TryParseDoubleInvariant(arg, out double value))
            {
                setValue((int)value);
            }
            else
            {
                setValue(0);
                setRaw(arg.Trim());
            }
        }

        private static bool TryParseDoubleInvariant(string s, out double v)
        {
            return double.TryParse(s.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out v);
        }

        private static double ParseDoubleInvariant(string s)
        {
            TryParseDoubleInvariant(s, out double v);
            return v;
        }
    }


    internal sealed class SwitchBlock
    {
        public int HeaderIndex { get; set; }

        public int BodyOpenIndex { get; set; }

        public int BodyCloseIndex { get; set; }

        public string BodyText { get; set; } = string.Empty;
    }

    internal sealed class CaseLabel
    {
        public string Label { get; set; } = string.Empty;

        public int LabelStart { get; set; }

        public int BodyStart { get; set; }
    }

    internal sealed class CaseBlock
    {
        public string Label { get; set; } = string.Empty;

        public string BodyText { get; set; } = string.Empty;

        public int Index { get; set; }
    }

    internal sealed class AttackFrameIfBlock
    {
        public int FrameNumber { get; set; }

        public string BlockText { get; set; } = string.Empty;

        public int Index { get; set; }

        public int Length { get; set; }
    }

    internal sealed class FunctionCallMatch
    {
        public int Index { get; set; }

        public int Length { get; set; }

        public string VariableName { get; set; } = string.Empty;

        public string FunctionName { get; set; } = string.Empty;

        public string ArgsText { get; set; } = string.Empty;
    }

    public sealed class AttackJson
    {
        [JsonPropertyName("version")]
        public int Version { get; set; } = 1;

        [JsonPropertyName("sprite")]
        public string Sprite { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("phases")]
        public List<AttackPhaseJson> Phases { get; set; } = new List<AttackPhaseJson>();
    }

    public sealed class AttackPhaseJson
    {
        [JsonPropertyName("lasts")]
        public string Lasts { get; set; } = "0";

        [JsonPropertyName("or")]
        public string Or { get; set; }

        [JsonPropertyName("attackStopState")]
        public string AttackStopState { get; set; }

        [JsonPropertyName("flags")]
        public List<AttackFlagJson> Flags { get; set; }

        [JsonPropertyName("frames")]
        public List<AttackFrameJson> Frames { get; set; } = new List<AttackFrameJson>();
    }

    public sealed class AttackFrameJson
    {
        [JsonPropertyName("frame")]
        public int FrameNumber { get; set; }

        [JsonPropertyName("animationFrame")]
        public int? AnimationFrame { get; set; }

        [JsonPropertyName("flags")]
        public List<AttackFlagJson> Flags { get; set; }

        [JsonPropertyName("hitboxes")]
        public List<AttackHitboxJson> Hitboxes { get; set; } = new List<AttackHitboxJson>();
    }

    public sealed class AttackFlagJson
    {
        [JsonPropertyName("type")]
        public string Type { get; set; }

        [JsonPropertyName("code")]
        public string Code { get; set; }

        [JsonPropertyName("scope")]
        public string Scope { get; set; }
    }

    public sealed class AttackHitboxJson
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("hitboxCreateFunction")]
        public string HitboxCreateFunction { get; set; }

        [JsonPropertyName("x")]
        public double X { get; set; }

        [JsonPropertyName("xRaw")]
        public string XRaw { get; set; }

        [JsonPropertyName("y")]
        public double Y { get; set; }

        [JsonPropertyName("yRaw")]
        public string YRaw { get; set; }

        [JsonPropertyName("xScale")]
        public double XScale { get; set; }

        [JsonPropertyName("xScaleRaw")]
        public string XScaleRaw { get; set; }

        [JsonPropertyName("yScale")]
        public double YScale { get; set; }

        [JsonPropertyName("yScaleRaw")]
        public string YScaleRaw { get; set; }

        [JsonPropertyName("damage")]
        public double Damage { get; set; }

        [JsonPropertyName("damageRaw")]
        public string DamageRaw { get; set; }

        [JsonPropertyName("baseKnockback")]
        public double BaseKnockback { get; set; }

        [JsonPropertyName("baseKnockbackRaw")]
        public string BaseKnockbackRaw { get; set; }

        [JsonPropertyName("knockbackScale")]
        public double KnockbackScale { get; set; }

        [JsonPropertyName("knockbackScaleRaw")]
        public string KnockbackScaleRaw { get; set; }

        [JsonPropertyName("hitlag")]
        public double Hitlag { get; set; }

        [JsonPropertyName("hitlagRaw")]
        public string HitlagRaw { get; set; }

        [JsonPropertyName("angle")]
        public int Angle { get; set; }

        [JsonPropertyName("angleRaw")]
        public string AngleRaw { get; set; }

        [JsonPropertyName("lasts")]
        public int? Lasts { get; set; }

        [JsonPropertyName("lastsRaw")]
        public string LastsRaw { get; set; }

        [JsonPropertyName("group")]
        public int Group { get; set; }

        [JsonPropertyName("groupRaw")]
        public string GroupRaw { get; set; }

        [JsonPropertyName("vfxStyle")]
        public string VfxStyle { get; set; }

        [JsonPropertyName("sfx")]
        public string Sfx { get; set; }
    }
}
