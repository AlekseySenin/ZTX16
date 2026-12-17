using ZTX16.Platform.Authoring;
using ZTX16.Platform.Runtime;
using ZTX16.VM;
using static ZTX16.VM.VmValue;

namespace ZTX16.Platform.Execution;

/// <summary>
/// The authoring syscalls (<c>workspace.*</c>, <c>projects.*</c>, <c>apps.*</c>). They are implemented for every
/// session but enter the syscall table only of a session with an <see cref="AuthoringContext"/> — a system app
/// of the environment. Anything else that imports them fails to link.
/// </summary>
internal static class AuthoringSyscalls
{
    /// <summary>Name prefixes of the authoring syscalls.</summary>
    public static readonly string[] Prefixes = ["workspace.", "projects.", "apps.", "code.", "images.", "assets.", "sounds.", "fonts.", "layouts.", "levels."];

    /// <summary>True if <paramref name="name"/> is an authoring syscall.</summary>
    public static bool IsAuthoring(string name) => Prefixes.Any(name.StartsWith);

    public static void Register(RuntimeSession session, Action<string, SyscallHandler> bind)
    {
        AuthoringContext? context = session.Authoring;
        AppEnvironment Env() => context!.Environment;
        Workspace Ws() => context!.Environment.Workspace;

        // Workspace
        bind("workspace.list", (c, a) => Ws().List(Text(c, a[0])) is { } list ? c.NewString(list) : 0);
        bind("workspace.exists", (c, a) => Ws().Exists(Text(c, a[0])) ? 1 : 0);
        bind("workspace.is_directory", (c, a) => Ws().IsDirectory(Text(c, a[0])) ? 1 : 0);
        bind("workspace.size", (c, a) => Ws().Size(Text(c, a[0])));
        bind("workspace.create_directory", (c, a) => c.NewString(Ws().CreateDirectory(Text(c, a[0]))));
        bind("workspace.delete", (c, a) => c.NewString(Ws().Delete(Text(c, a[0]), ToI32(a[1]) != 0)));
        bind("workspace.move", (c, a) => c.NewString(Ws().Move(Text(c, a[0]), Text(c, a[1]))));
        bind("workspace.copy", (c, a) => c.NewString(Ws().Copy(Text(c, a[0]), Text(c, a[1]))));
        bind("workspace.read_text", (c, a) => Ws().ReadText(Text(c, a[0])) is { } text ? c.NewString(text) : 0);
        bind("workspace.write_text", (c, a) => c.NewString(Ws().WriteText(Text(c, a[0]), Text(c, a[1]))));
        bind("workspace.read_bytes", (c, a) => Ws().ReadBytes(Text(c, a[0])) is { } bytes ? c.NewByteArray(bytes) : 0);
        bind("workspace.write_bytes", (c, a) => c.NewString(Ws().WriteBytes(Text(c, a[0]), c.ReadByteArray(a[1]) ?? [])));

        // Projects
        bind("projects.is_project", (c, a) => Ws().Resolve(Text(c, a[0]), out _) is { } dir && Env().Tools.IsProject(dir) ? 1 : 0);
        bind("projects.create", (c, a) =>
        {
            string? dir = Ws().Resolve(Text(c, a[0]), out string error);
            string name = Text(c, a[1]);
            return c.NewString(dir is null ? error : Guard(() => { Env().Tools.Create(dir, name); Env().ApplyProjectScreen(dir); return string.Empty; }));
        });
        bind("projects.build", (c, a) => Build(Text(c, a[0])) ? 1 : 0);
        bind("projects.output", (c, _) => c.NewString(context!.LastOutput));
        bind("projects.last_cartridge", (c, _) => c.NewString(context!.LastCartridge));
        bind("projects.extract", (c, a) =>
        {
            string? cartridge = Ws().Resolve(Text(c, a[0]), out string error);
            string? dir = cartridge is null ? null : Ws().Resolve(Text(c, a[1]), out error);
            return c.NewString(cartridge is null || dir is null ? error
                : !File.Exists(cartridge) ? "no such cartridge"
                : Guard(() => { Env().Tools.Extract(cartridge, dir); return string.Empty; }));
        });
        bind("projects.screen", (c, a) =>
        {
            string? dir = Ws().Resolve(Text(c, a[0]), out _);
            string? text = dir is null ? null : ReadConfig(dir);
            if (text is null)
            {
                return c.NewString("");
            }

            try
            {
                ZTX16.Cartridge.ScreenConfig screen = ZTX16.Cartridge.ProjectConfig.Parse(text).Screen;
                return c.NewString($"{screen.Width}x{screen.Height}");
            }
            catch (ZTX16.Cartridge.ProjectException)
            {
                return c.NewString("");
            }
        });
        bind("projects.set_screen", (c, a) =>
        {
            string? dir = Ws().Resolve(Text(c, a[0]), out string error);
            int width = ToI32(a[1]), height = ToI32(a[2]);
            string? text = dir is null ? null : ReadConfig(dir);
            if (dir is null || text is null)
            {
                return c.NewString(dir is null ? error : "not a project");
            }

            if (!ZTX16.Cartridge.ScreenConfig.IsValid(width, height))
            {
                return c.NewString($"each side must be {ZTX16.Cartridge.ScreenConfig.Min}..{ZTX16.Cartridge.ScreenConfig.Max} pixels in steps of {ZTX16.Cartridge.ScreenConfig.Step}");
            }

            return c.NewString(Guard(() =>
            {
                ZTX16.Cartridge.ProjectConfig config = ZTX16.Cartridge.ProjectConfig.Parse(text);
                config.Screen = new ZTX16.Cartridge.ScreenConfig { Width = width, Height = height };
                File.WriteAllText(Path.Combine(dir, ZTX16.Cartridge.ProjectConfig.FileName), config.ToJson());
                return string.Empty;
            }));
        });

        static string? ReadConfig(string dir)
        {
            string path = Path.Combine(dir, ZTX16.Cartridge.ProjectConfig.FileName);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }

        // Project settings (F8): one value of the config by key, and changing it.
        bind("projects.get", (c, a) =>
        {
            string? dir = Ws().Resolve(Text(c, a[0]), out _);
            string? text = dir is null ? null : ReadConfig(dir);
            if (text is null)
            {
                return c.NewString("");
            }

            try
            {
                return c.NewString(ProjectSetting(ZTX16.Cartridge.ProjectConfig.Parse(text), Text(c, a[1])));
            }
            catch (ZTX16.Cartridge.ProjectException)
            {
                return c.NewString("");
            }
        });
        bind("projects.set", (c, a) =>
        {
            string? dir = Ws().Resolve(Text(c, a[0]), out string error);
            string? text = dir is null ? null : ReadConfig(dir);
            if (dir is null || text is null)
            {
                return c.NewString(dir is null ? error : "not a project");
            }

            string key = Text(c, a[1]), value = Text(c, a[2]);
            return c.NewString(Guard(() => SetProjectSetting(dir, ZTX16.Cartridge.ProjectConfig.Parse(text), key, value)));
        });
        bind("projects.categories", (c, _) => c.NewString(string.Join("\n", ZTX16.Cartridge.ProjectConfig.StandardDirectories().Keys)));

        // The current project: the one the Console is in or last created, which the project settings (F8) edit.
        bind("apps.project", (c, _) => c.NewString(Env().CurrentProject));
        bind("apps.set_project", (c, a) =>
        {
            string path = Text(c, a[0]);
            bool ok = Ws().Resolve(path, out _) is { } dir && Env().Tools.IsProject(dir);
            if (ok)
            {
                Env().CurrentProject = path;
            }

            return ok ? 1 : 0;
        });

        bind("projects.run", (c, a) =>
        {
            string path = Text(c, a[0]);
            string? full = Ws().Resolve(path, out string error);
            if (full is null)
            {
                return c.NewString(error);
            }

            if (Directory.Exists(full))
            {
                if (!Build(path))
                {
                    return c.NewString(context!.LastOutput);
                }

                full = Ws().Resolve(context!.LastCartridge, out _)!;
            }
            else if (!File.Exists(full))
            {
                return c.NewString("not found");
            }

            return c.NewString(Env().Run(context!.App, full));
        });

        // Apps
        bind("apps.count", (_, _) => Env().SystemApps.Count);
        bind("apps.name", (c, a) =>
        {
            int index = ToI32(a[0]);
            IReadOnlyList<string> apps = Env().SystemApps;
            return (uint)index < (uint)apps.Count ? c.NewString(apps[index]) : throw new ArgumentOutOfRangeException(nameof(a), index, $"There are {apps.Count} apps.");
        });
        bind("apps.launch", (c, a) => Env().Launch(context!.App, Text(c, a[0]), Text(c, a[1])) ? 1 : 0);
        bind("apps.request", (c, _) =>
        {
            string request = context!.App.Request;
            context.App.Request = string.Empty;
            return c.NewString(request);
        });
        bind("apps.message", (c, _) => c.NewString(context!.App.Messages.TryDequeue(out string? message) ? message : string.Empty));
        bind("apps.activations", (_, _) => context!.App.Activations);
        bind("apps.back", (_, _) => { Env().Back(context!.App); return 0; });
        bind("apps.apply_settings", (_, _) => { Env().ApplySettings(); return 0; });
        // The AI app (F10): a chat with the host's assistant in the current project's folder. poll returns the new
        // events, each a kind letter (T text, A action, E error, D done) and its text, separated by (char)30.
        bind("assistant.check", (c, _) => c.NewString(Env().Assistant is { } a ? a.Check() : "This ZTX16 has no assistant."));
        bind("assistant.send", (c, a) =>
        {
            if (Env().Assistant is not { } assistant)
            {
                return c.NewString("This ZTX16 has no assistant.");
            }

            string folder = Ws().Resolve(Env().CurrentProject, out _) is { } dir && Directory.Exists(dir) ? dir : Ws().Root;
            return c.NewString(assistant.Send(Text(c, a[0]), folder));
        });
        bind("assistant.poll", (c, _) => c.NewString(Env().Assistant is { } a
            ? string.Join((char)30, a.Drain().Select(e => e.Code + e.Text))
            : ""));
        bind("assistant.busy", (_, _) => Env().Assistant is { Busy: true } ? 1 : 0);
        bind("assistant.stop", (_, _) => { Env().Assistant?.Stop(); return 0; });
        bind("assistant.reset", (_, _) => { Env().Assistant?.Reset(); return 0; });
        bind("apps.new_window", (_, _) => Env().NewWindow is { } open && open() ? 1 : 0);
        bind("apps.get_clipboard", (c, _) => c.NewString(Env().Clipboard.GetText()));
        bind("apps.set_clipboard", (c, a) => { Env().Clipboard.SetText(Text(c, a[0])); return 0; });
        bind("apps.version", (c, _) => c.NewString("ZTX16 " + (typeof(AppEnvironment).Assembly.GetName().Version?.ToString(3) ?? "0.0.0")));

        // Live code analysis (code editor): requests run on a worker thread; the app polls for the result.
        bind("code.analyze", (c, a) =>
        {
            string text = Text(c, a[1]);
            if (Env().CodeAnalysis is not { } analysis || context!.AnalysisTask is { IsCompleted: false } || ProjectFile(Text(c, a[0])) is not var (dir, file))
            {
                return 0;
            }

            context.AnalysisTask = Task.Run(() => analysis.Analyze(dir, file, text));
            return 1;
        });
        bind("code.analysis_ready", (_, _) =>
        {
            if (context!.AnalysisTask is not { IsCompleted: true } task)
            {
                return 0;
            }

            context.Analysis = task.IsCompletedSuccessfully ? task.Result : new CodeAnalysisInfo([], []);
            context.AnalysisTask = null;
            return 1;
        });
        bind("code.problems", (c, _) => c.NewString(string.Join("\n", (context!.Analysis?.Problems ?? []).Select(p =>
            $"{(p.IsError ? 'E' : 'W')}\t{p.Line}\t{p.Column}\t{p.EndLine}\t{p.EndColumn}\t{p.Id}\t{p.Message.Replace('\n', ' ').Replace('\t', ' ')}"))));
        bind("code.colors", (c, _) =>
        {
            IReadOnlyList<CodeColorInfo> colors = context!.Analysis?.Colors ?? [];
            int[] packed = new int[colors.Count * 4];
            for (int i = 0; i < colors.Count; i++)
            {
                (packed[i * 4], packed[(i * 4) + 1], packed[(i * 4) + 2], packed[(i * 4) + 3]) = (colors[i].Line, colors[i].Column, colors[i].Length, colors[i].Kind);
            }

            return c.NewInt32Array(packed);
        });
        bind("code.complete", (c, a) =>
        {
            string text = Text(c, a[1]);
            int line = ToI32(a[2]), column = ToI32(a[3]);
            if (Env().CodeAnalysis is not { } analysis || context!.CompletionTask is { IsCompleted: false } || ProjectFile(Text(c, a[0])) is not var (dir, file))
            {
                return 0;
            }

            context.CompletionTask = Task.Run(() => analysis.Complete(dir, file, text, line, column));
            return 1;
        });
        bind("code.reference", (c, _) => c.NewString(Env().CodeAnalysis?.ApiReference() ?? ""));
        bind("code.completion_ready", (_, _) =>
        {
            if (context!.CompletionTask is not { IsCompleted: true } task)
            {
                return 0;
            }

            context.Completion = task.IsCompletedSuccessfully ? task.Result : new CodeCompletionInfo(0, []);
            context.CompletionTask = null;
            return 1;
        });
        bind("code.completion", (c, _) =>
        {
            CodeCompletionInfo? completion = context!.Completion;
            if (completion is null)
            {
                return c.NewString("");
            }

            IEnumerable<string> items = completion.Items.Select(i => $"{i.Kind}\t{i.Label}\t{i.Detail.Replace('\n', ' ').Replace('\t', ' ')}");
            return c.NewString(string.Join("\n", items.Prepend(completion.StartColumn.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        });

        // (project directory, project-relative file) of a workspace file, or null if it is not in a project.
        (string Directory, string File)? ProjectFile(string path)
        {
            string? full = Ws().Resolve(path, out _);
            string? dir = full is null ? null : System.IO.Path.GetDirectoryName(full);
            while (dir is not null && dir.Length >= Ws().Root.Length)
            {
                if (Env().Tools.IsProject(dir))
                {
                    return (dir, System.IO.Path.GetRelativePath(dir, full!).Replace('\\', '/'));
                }

                dir = System.IO.Path.GetDirectoryName(dir);
            }

            return null;
        }

        // Host file dialogs (import/export): the app never sees host paths, only the chosen file's name.
        bind("apps.open_dialog", (c, a) => StartDialog(Text(c, a[0]), null));
        bind("apps.save_dialog", (c, a) => StartDialog(Text(c, a[1]), Text(c, a[0])));
        bind("apps.dialog_state", (_, _) => context!.DialogState);
        bind("apps.dialog_name", (c, _) => c.NewString(context!.DialogPath is { } chosen ? System.IO.Path.GetFileName(chosen) : ""));

        // Images: tilemap PNGs in the workspace, import/export through the dialogs.
        bind("images.load_tilemap", (c, a) =>
        {
            byte[]? png = Ws().ReadBytes(Text(c, a[0]));
            if (png is null)
            {
                context!.ImageError = "cannot read the file";
                return 0;
            }

            try
            {
                return c.NewByteArray(ZTX16.Cartridge.TilemapFormat.Pixels(ZTX16.Cartridge.TilemapFormat.FromPng(png, Text(c, a[0])), "tilemap"));
            }
            catch (ZTX16.Cartridge.ProjectException e)
            {
                context!.ImageError = e.Message;
                return 0;
            }
        });
        bind("images.save_tilemap", (c, a) =>
        {
            byte[]? png = TilemapPng(c.ReadByteArray(a[1]), c.ReadByteArray(a[2]));
            return c.NewString(png is null ? context!.ImageError : Ws().WriteBytes(Text(c, a[0]), png));
        });
        bind("images.import", (c, a) =>
        {
            byte[]? palette = c.ReadByteArray(a[0]);
            if (context!.DialogState != 1 || context.DialogPath is not { } chosen || palette is not { Length: 96 })
            {
                context.ImageError = "no file chosen";
                return 0;
            }

            try
            {
                byte[] indices = ZTX16.Cartridge.PngImport.ToIndices(File.ReadAllBytes(chosen), palette, out int width, out int height);
                (context.ImportWidth, context.ImportHeight) = (width, height);
                return c.NewByteArray(indices);
            }
            catch (Exception e) when (e is ZTX16.Cartridge.ProjectException or IOException or UnauthorizedAccessException or InvalidDataException)
            {
                context.ImageError = e.Message;
                return 0;
            }
        });
        bind("images.import_width", (_, _) => context!.ImportWidth);
        bind("images.import_height", (_, _) => context!.ImportHeight);
        bind("images.export", (c, a) =>
        {
            if (context!.DialogState != 1 || context.DialogPath is not { } chosen)
            {
                return c.NewString("no file chosen");
            }

            byte[]? png = TilemapPng(c.ReadByteArray(a[0]), c.ReadByteArray(a[1]));
            if (png is null)
            {
                return c.NewString(context.ImageError);
            }

            try
            {
                File.WriteAllBytes(chosen, png);
                return c.NewString("");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return c.NewString(e.Message);
            }
        });
        bind("images.error", (c, _) => c.NewString(context!.ImageError));

        // Assets: tile regions, sprites and animations of the graphics editor as flat integer arrays.
        bind("assets.load", (c, a) =>
        {
            int[]? data = AssetCodec.Load(Ws(), Text(c, a[0]), out string tilemap, out string error);
            context!.AssetTilemap = tilemap;
            context.AssetError = error;
            return data is null ? 0 : c.NewInt32Array(data);
        });
        bind("assets.tilemap", (c, _) => c.NewString(context!.AssetTilemap));
        bind("assets.error", (c, _) => c.NewString(context!.AssetError));
        bind("assets.save_region", (c, a) => c.NewString(AssetCodec.SaveRegion(Ws(), Text(c, a[0]), Text(c, a[1]),
            ToI32(a[2]), ToI32(a[3]), ToI32(a[4]), ToI32(a[5]))));
        bind("assets.save_sprite", (c, a) => c.NewString(AssetCodec.SaveSprite(Ws(), Text(c, a[0]), Text(c, a[1]),
            ToI32(a[2]), c.ReadInt32Array(a[3]) ?? [])));
        bind("assets.save_animation", (c, a) => c.NewString(AssetCodec.SaveAnimation(Ws(), Text(c, a[0]), Text(c, a[1]),
            ToI32(a[2]), c.ReadInt32Array(a[3]) ?? [], c.ReadInt32Array(a[4]) ?? [])));

        // Fonts: font resources of the font editor, and the built-in glyphs a new font starts from.
        bind("fonts.load", (c, a) =>
        {
            int[]? data = FontCodec.Load(Ws(), Text(c, a[0]), out string tilemap, out string error);
            context!.FontTilemap = tilemap;
            context.FontError = error;
            return data is null ? 0 : c.NewInt32Array(data);
        });
        bind("fonts.tilemap", (c, _) => c.NewString(context!.FontTilemap));
        bind("fonts.error", (c, _) => c.NewString(context!.FontError));
        bind("fonts.save", (c, a) => c.NewString(FontCodec.Save(Ws(), Text(c, a[0]), Text(c, a[1]), c.ReadInt32Array(a[2]) ?? [])));
        bind("fonts.system_glyphs", (c, _) => c.NewInt32Array(FontCodec.SystemGlyphs()));

        // Layouts: alternative keyboard layouts; the editors' own typing can use one.
        bind("levels.load", (c, a) =>
        {
            int[]? data = LevelCodec.Load(Ws(), Text(c, a[0]), out string strings, out string error);
            context!.LevelStrings = strings;
            context.LevelError = error;
            return data is null ? 0 : c.NewInt32Array(data);
        });
        bind("levels.strings", (c, _) => c.NewString(context!.LevelStrings));
        bind("levels.error", (c, _) => c.NewString(context!.LevelError));
        bind("levels.save", (c, a) => c.NewString(LevelCodec.Save(Ws(), Text(c, a[0]), c.ReadInt32Array(a[1]) ?? [], Text(c, a[2]))));
        bind("layouts.load", (c, a) =>
        {
            int[]? data = LayoutCodec.Load(Ws(), Text(c, a[0]), out string error);
            context!.FontError = error;
            return data is null ? 0 : c.NewInt32Array(data);
        });
        bind("layouts.error", (c, _) => c.NewString(context!.FontError));
        bind("layouts.save", (c, a) => c.NewString(LayoutCodec.Save(Ws(), Text(c, a[0]), c.ReadInt32Array(a[1]) ?? [])));
        bind("layouts.use", (c, a) =>
        {
            string path = Text(c, a[0]);
            if (path.Length == 0)
            {
                Env().Layout.Use(null);
                return c.NewString("");
            }

            ZTX16.Cartridge.LayoutDefinition? layout = LayoutCodec.Parse(Ws(), path, out string error);
            if (layout is not null)
            {
                bool on = Env().Layout.On;
                Env().Layout.Use(layout);
                Env().Layout.On = on;
            }

            return c.NewString(error);
        });

        // Sounds: audio resources of the sound editor, live audio from unsaved data, import and export.
        bind("sounds.load", (c, a) =>
        {
            int[]? data = SoundCodec.Load(Ws(), Text(c, a[0]), out string text, out string error);
            context!.SoundText = text;
            context.SoundError = error;
            return data is null ? 0 : c.NewInt32Array(data);
        });
        bind("sounds.text", (c, _) => c.NewString(context!.SoundText));
        bind("sounds.error", (c, _) => c.NewString(context!.SoundError));
        bind("sounds.save", (c, a) => c.NewString(SoundCodec.Save(Ws(), Text(c, a[0]), c.ReadInt32Array(a[1]) ?? [], Text(c, a[2]))));
        bind("sounds.load_sample", (c, a) =>
        {
            byte[]? pcm = SoundCodec.LoadSample(Ws(), Text(c, a[0]), out string error);
            context!.SoundError = error;
            return pcm is null ? 0 : c.NewByteArray(pcm);
        });
        bind("sounds.save_sample", (c, a) => c.NewString(SoundCodec.SaveSample(Ws(), Text(c, a[0]), c.ReadByteArray(a[1]) ?? [])));
        bind("sounds.use_sample", (c, a) =>
        {
            byte[] pcm = c.ReadByteArray(a[1]) ?? [];
            if (pcm.Length > 0)
            {
                session.Audio.UseSample(ToI32(a[0]), SoundCodec.Signed(pcm));
            }

            return 0;
        });
        bind("sounds.use_wavetable", (c, a) =>
        {
            byte[] table = c.ReadByteArray(a[1]) ?? [];
            if (table.Length == ZTX16.Cartridge.WavetableFormat.Length)
            {
                session.Audio.UseWavetable(ToI32(a[0]), SoundCodec.Signed(table));
            }

            return 0;
        });
        bind("sounds.mic_start", (_, _) =>
        {
            context!.Recording.Clear();
            context.MicrophoneOn = Env().Microphone is { } mic && mic.Start();
            return context.MicrophoneOn ? 1 : 0;
        });
        bind("sounds.mic_level", (_, _) =>
        {
            // Takes in what was recorded since the last call; the level is its loudest sample.
            float level = 0f;
            if (context!.MicrophoneOn && Env().Microphone is { } mic)
            {
                float[] samples = mic.Drain();
                int room = ZTX16.Cartridge.SampleFormat.MaxFrames - context.Recording.Count;
                context.Recording.AddRange(samples.Take(Math.Max(0, room)));
                level = samples.Length == 0 ? 0f : samples.Max(Math.Abs);
            }

            return ZTX16.VM.VmValue.FromF32(level);
        });
        bind("sounds.mic_length", (_, _) => context!.Recording.Count);
        bind("sounds.mic_stop", (c, _) =>
        {
            if (context!.MicrophoneOn && Env().Microphone is { } mic)
            {
                context.Recording.AddRange(mic.Drain().Take(Math.Max(0, ZTX16.Cartridge.SampleFormat.MaxFrames - context.Recording.Count)));
                mic.Stop();
            }

            context.MicrophoneOn = false;
            byte[] pcm = context.Recording.Select(s => (byte)(Math.Clamp((int)MathF.Round(s * 127f), -127, 127) + 128)).ToArray();
            context.Recording.Clear();
            return pcm.Length == 0 ? 0 : c.NewByteArray(pcm);
        });
        bind("sounds.process", (c, a) => c.NewByteArray(SampleTools.Process(c.ReadByteArray(a[0]) ?? [], ToI32(a[1]), ToI32(a[2]), ToI32(a[3]), ZTX16.VM.VmValue.ToF32(a[4]))));
        bind("sounds.make_sample", (c, a) => SampleTools.Make(Text(c, a[0])) is { } pcm ? c.NewByteArray(pcm) : 0);
        bind("sounds.import", (c, a) =>
        {
            if (context!.DialogState != 1 || context.DialogPath is not { } chosen)
            {
                context.SoundError = "no file chosen";
                return c.NewString("");
            }

            string path = SoundCodec.Import(Ws(), Text(c, a[0]), chosen, out string error);
            context.SoundError = error;
            return c.NewString(path);
        });
        bind("sounds.export", (c, a) =>
        {
            byte[]? data = Ws().ReadBytes(Text(c, a[0]));
            if (data is null || context!.DialogState != 1 || context.DialogPath is not { } chosen)
            {
                return c.NewString(data is null ? "cannot read the file" : "no file chosen");
            }

            return c.NewString(Guard(() => { File.WriteAllBytes(chosen, data); return string.Empty; }));
        });

        // A 256×256 indexed PNG from tilemap pixels (row 0 at the bottom) and a 32 × RGB palette.
        byte[]? TilemapPng(byte[]? pixels, byte[]? palette)
        {
            if (pixels is not { Length: 65536 } || palette is not { Length: 96 })
            {
                context!.ImageError = "a tilemap is 256×256 pixels with a 32-colour palette";
                return null;
            }

            byte[] data = new byte[65536 + 96];
            pixels.CopyTo(data, 0);
            palette.CopyTo(data, 65536);
            return ZTX16.Cartridge.TilemapFormat.ToPng(data, "tilemap");
        }

        long StartDialog(string extensions, string? defaultName)
        {
            if (Env().Dialogs is not { } dialogs || context!.DialogState == 0)
            {
                return 0;
            }

            string[] list = extensions.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            context.DialogPath = null;
            context.DialogState = 0;
            AuthoringContext target = context;
            void Done(string? path)
            {
                target.DialogPath = path;
                target.DialogState = path is null ? 2 : 1;
            }

            if (defaultName is null)
            {
                dialogs.Open(list, Done);
            }
            else
            {
                dialogs.Save(defaultName, list, Done);
            }

            return 1;
        }

        bool Build(string path)
        {
            string? dir = Ws().Resolve(path, out string error);
            context!.LastCartridge = string.Empty;
            if (dir is null || !Directory.Exists(dir) || !Env().Tools.IsProject(dir))
            {
                context.LastOutput = dir is null ? error : "not a project directory";
                return false;
            }

            try
            {
                (string cartridge, string message) = Env().Tools.Build(dir);
                string virtualCartridge = Ws().ToVirtual(cartridge) ?? string.Empty;
                context.LastOutput = virtualCartridge.Length > 0 ? message.Replace(cartridge, virtualCartridge, StringComparison.OrdinalIgnoreCase) : message;
                context.LastCartridge = virtualCartridge;
                return true;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                context.LastOutput = e.Message;
                return false;
            }
        }
    }

    private static string Text(ISyscallContext context, long slot) => context.ReadString(slot) ?? string.Empty;

    // A config value by key: name, gameId, version, screen ("WxH"), tps, or "dir:" + category.
    private static string ProjectSetting(ZTX16.Cartridge.ProjectConfig config, string key) => key switch
    {
        "name" => config.Name,
        "gameId" => config.GameId,
        "version" => config.Version,
        "screen" => $"{config.Screen.Width}x{config.Screen.Height}",
        "tps" => config.Tps.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ when key.StartsWith("dir:", StringComparison.Ordinal) => config.Directories.GetValueOrDefault(key[4..]) ?? string.Empty,
        _ => string.Empty,
    };

    // Changes one config value (validated) and saves the config; a new folder for a category also moves the old folder.
    private static string SetProjectSetting(string dir, ZTX16.Cartridge.ProjectConfig config, string key, string value)
    {
        value = value.Trim();
        string? moveFrom = null;
        switch (key)
        {
            case "name":
                config.Name = value;
                break;
            case "gameId":
                config.GameId = value;
                break;
            case "version":
                config.Version = value;
                break;
            case "screen":
                int x = value.IndexOf('x');
                if (x <= 0 || !int.TryParse(value[..x], out int width) || !int.TryParse(value[(x + 1)..], out int height))
                {
                    return "the screen is WIDTHxHEIGHT, e.g. 320x240";
                }

                config.Screen = new ZTX16.Cartridge.ScreenConfig { Width = width, Height = height };
                break;
            case "tps":
                if (!int.TryParse(value, out int tps))
                {
                    return "ticks per second is a number";
                }

                config.Tps = tps;
                break;
            default:
                if (!key.StartsWith("dir:", StringComparison.Ordinal) || !config.Directories.ContainsKey(key[4..]))
                {
                    return $"unknown setting '{key}'";
                }

                moveFrom = config.Directories[key[4..]];
                config.Directories[key[4..]] = value.Replace('\\', '/').Trim('/');
                break;
        }

        config.Validate();
        if (moveFrom is not null)
        {
            string from = Path.GetFullPath(Path.Combine(dir, moveFrom)), to = Path.GetFullPath(Path.Combine(dir, config.Directories[key[4..]]));
            if (!to.StartsWith(Path.GetFullPath(dir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return "the folder must be inside the project";
            }

            if (Directory.Exists(from) && !Directory.Exists(to) && !from.Equals(to, StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                Directory.Move(from, to);
            }
        }

        File.WriteAllText(Path.Combine(dir, ZTX16.Cartridge.ProjectConfig.FileName), config.ToJson());
        return string.Empty;
    }

    private static string Guard(Func<string> action)
    {
        try
        {
            return action();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return e.Message;
        }
    }
}
