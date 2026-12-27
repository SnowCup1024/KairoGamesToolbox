using KairosoftGameToolbox.Core.Settings;

namespace KairoMods;

internal sealed class Panel
{
    public const int Width = 344, Height = GameInfo.Height;
    private const int Edge = 7, Radius = 19;
    private const uint White = 0xFFF6F6F6, Muted = 0xFFBDBDBD, Dark = 0xFF171717;
    public enum Part { None, Body, Drag, Minimize, Close, Minus, Reset, Plus, Stop, Cancel, Apply, Field, Cheats, Steam, Confirm, Previous, Next,
        Group = 20, Row = 30, Less = 40, More = 50 }
    public ModShortcut Binding { get; set; }
    public string Shortcut => Binding.ToString();
    private float fold;
    public bool Minimized;
    private bool SummaryOnly => controls.Cheats && group < 0 && !Confirming && edit == null;
    public int Zoom = 100;
    public Part Hover;
    private readonly Controls controls;
    private readonly List<(int X, int Y, int W, int H, Part Id)> targets = new();
    private static readonly int[] Steps = { 1, 2, 3, 5, 10, 20 };
    private int group, session, page;
    private const int PageSize = 6, SummarySize = 8;
    private bool Paged(Group section) => controls.Groups.Length > 4 && !ReferenceEquals(section,controls.Normal) && section.Items.Length > PageSize;
    private int Offset(Group section) => Paged(section) && group >= 0 && ReferenceEquals(section,Section) ? page * PageSize : 0;
    private Option? edit;
    private string input = "", message = "";
    private long expires, nextRefresh;
    private enum Risk { None, EnableCheats, Block, Unblock, ExitAndUnblock }
    private Risk pending;
    private bool Confirming => pending != Risk.None;
    private bool replace;
    public bool Typing => edit?.Kind is ControlKind.Amount or ControlKind.Factor;
    private bool Warning => controls.BlockSteam && controls.GuardFailed;
    private bool ShowSteam => controls.Cheats || controls.BlockSteam || !controls.Ready;
    private bool SteamPrompt => pending is Risk.Block or Risk.Unblock;
    private int Top => 94 + (Warning ? 32 : 0) + (controls.SaveFailed ? 32 : 0);
    private Group Section => controls.Cheats ? controls.Groups[group] : controls.Normal;
    private readonly Action<string> log;

    private const int Header = 42, Row = 40;
    private readonly float[] body;
    private readonly Dictionary<Option, float> switches = new();
    private readonly Option[] options;
    private float summary, cheatSlide, steamSlide;
    private int enabledCount;
    private bool showingGroups;

    public Panel(ModShortcut binding, Controls controls, Action<string> log)
    {
        (Binding, this.controls, this.log) = (binding, controls, log);
        body = new float[controls.Groups.Length];
        options = controls.Items.ToArray();
        foreach (var item in options) switches[item] = 0;
    }

    private int Rows(Group section)
    {
        int count = section.Items.Length;
        if (Paged(section)) count = Math.Min(PageSize, count - Offset(section)) + 1;
        return (count + (section.ShowZoom ? 1 : 0)) * Row + (section.DividerBefore == null ? 0 : 8);
    }

    // Use the same interpolated heights for painting, clipping and pointer bounds.
    public bool Animate(float seconds)
    {
        bool moving = false;
        float step = 1 - MathF.Exp(-19 * seconds);
        float Move(float current, float goal, float epsilon = .6f)
        {
            if (current == goal) return goal;
            moving = true;
            float next = current + (goal-current)*step;
            return Math.Abs(next-goal) < epsilon ? goal : next;
        }

        fold = Move(fold,Minimized ? 1 : 0,.002f);
        cheatSlide = Move(cheatSlide,controls.Cheats ? 1 : 0,.015f);
        steamSlide = Move(steamSlide,controls.BlockSteam ? 1 : 0,.015f);
        enabledCount = 0;
        foreach (var item in options)
        {
            if (item.Enabled) enabledCount++;
            if (item.Kind == ControlKind.Switch || item.Max == 2)
                switches[item] = Move(switches[item],item.Enabled ? 1 : 0,.015f);
        }
        if (controls.Cheats != showingGroups)
        {
            showingGroups = controls.Cheats;
            Array.Clear(body, 0, body.Length);
            summary = 0;
            if (showingGroups && group >= 0) body[group] = Rows(controls.Groups[group]);
        }
        if (showingGroups)
        {
            for (int i = 0; i < body.Length; i++)
                body[i] = Move(body[i],i == group ? Rows(controls.Groups[i]) : 0);
            int rows = Math.Max(1,(enabledCount+1)/2);
            if (group < 0 && controls.Groups.Length > 4)
            {
                page = Math.Min(page, Math.Max(0,enabledCount-1)/SummarySize);
                rows = Math.Min(4,rows) + (enabledCount > SummarySize ? 1 : 0);
            }
            summary = Move(summary,group < 0 ? 36 + rows*32 : 0);
        }
        return moving;
    }

    public int VisibleHeight => 62 + (int)MathF.Round((FullHeight-62)*(1-fold));

    private int FullHeight
    {
        get
        {
            if (Confirming) return Top + 286;
            if (edit?.Kind == ControlKind.Action) return Top + 394;
            if (!controls.Cheats) return Top + (ShowSteam ? 2 : 1)*Header + Rows(controls.Normal) + 96;
            int height = Top + (2 + body.Length)*Header + (int)summary + (SummaryOnly ? 68 : 96);
            foreach (float size in body) height += (int)size;
            return height;
        }
    }

    public Part Hit(float x, float y)
    {
        const float inset = Edge + Radius;
        float dx = x - Math.Clamp(x, inset, Width-inset);
        float dy = y - Math.Clamp(y, inset, VisibleHeight-inset);
        if (dx*dx + dy*dy > Radius*Radius) return Part.None;
        if (y < 54) return x >= 289 ? Part.Close : x >= 255 ? Part.Minimize : Part.Drag;
        if (fold > 0 || Minimized) return Part.Body;
        foreach (var t in targets)
            if (x >= t.X && x < t.X+t.W && y >= t.Y && y < t.Y+t.H) return t.Id;
        return Part.Body;
    }

    public void Cancel()
    {
        pending = Risk.None;
        edit = null;
        message = "";
        Hover = Part.None;
        nextRefresh = 0;
    }

    public bool Tick(bool open)
    {
        long now = MenuClock.Milliseconds;
        bool redraw = false;
        if (message.Length != 0 && now >= expires) { message = ""; redraw = true; }
        if (now < nextRefresh) return redraw;
        nextRefresh = now + 350;
        controls.Prepare();
        if (!open && !controls.Cheats && !controls.Items.Any(i => i.Enabled)) return redraw;
        var previous = controls.Status;
        controls.Refresh();
        if (session != controls.Session || (!controls.Ready && (edit != null || (Confirming && !SteamPrompt))))
        {
            session = controls.Session;
            Cancel();
            return true;
        }
        return redraw || previous != controls.Status;
    }

    private void Notice(string text)
    {
        message = text;
        expires = MenuClock.Milliseconds + 2600;
    }

    private long Max => edit?.Kind == ControlKind.Factor ? edit.Max : controls.Maximum(edit!);

    public void Key(UnityEngine.KeyCode key, bool control)
    {
        if (!Typing) return;
        if (key == UnityEngine.KeyCode.Escape) { Cancel(); return; }
        if (key is UnityEngine.KeyCode.Return or UnityEngine.KeyCode.KeypadEnter)
        {
            Activate(Part.Apply);
            return;
        }
        if (control && key == UnityEngine.KeyCode.A) { replace = true; return; }
        if (key is UnityEngine.KeyCode.Backspace or UnityEngine.KeyCode.Delete)
        {
            if (replace || key == UnityEngine.KeyCode.Delete) input = "";
            else if (input.Length > 0) input = input[..^1];
        }
        else
        {
            int digit = key - UnityEngine.KeyCode.Alpha0;
            if (digit is < 0 or > 9) digit = key - UnityEngine.KeyCode.Keypad0;
            if (digit is < 0 or > 9 || control) return;
            string next = (replace || input == "0" ? "" : input) + digit;
            int min = edit!.Kind == ControlKind.Factor ? 1 : 0;
            if (!long.TryParse(next, out long candidate) || candidate < min || candidate > Max)
            {
                Notice($"允许范围   {min} 至 {Max:N0}");
                return;
            }
            input = next;
        }
        message = "";
        replace = false;
    }

    public void Activate(Part part)
    {
        if (Typing)
        {
            if (part == Part.Field) { replace = true; return; }
            if (part != Part.Apply) Cancel();
        }
        if (part is Part.Body or Part.None or Part.Drag) return;
        if (part == Part.Cancel) { Cancel(); return; }
        if (Confirming)
        {
            if (part == Part.Confirm)
            {
                controls.Refresh();
                if ((controls.Ready || SteamPrompt) && session == controls.Session)
                {
                    switch (pending)
                    {
                        case Risk.EnableCheats: controls.SetCheats(true); break;
                        case Risk.Block: controls.SetSteamBlocked(true); break;
                        case Risk.Unblock: controls.SetSteamBlocked(false); break;
                        case Risk.ExitAndUnblock:
                            controls.SetCheats(false);
                            controls.SetSteamBlocked(false);
                            group = page = 0;
                            break;
                    }
                }
                Cancel();
            }
            return;
        }
        if (part == Part.Stop) { controls.Reset(); Notice("已关闭所有持续效果"); return; }
        if (part == Part.Cheats && controls.Cheats && !controls.BlockSteam)
        {
            controls.SetCheats(false);
            group = page = 0;
            Cancel();
            return;
        }
        if (part >= Part.Group && part < Part.Row)
        {
            page = 0;
            group = group == part-Part.Group ? -1 : part-Part.Group;
            message = "";
            return;
        }
        if (part is Part.Previous or Part.Next)
        {
            message = "";
            int last = group < 0 ? (enabledCount-1)/SummarySize : (Section.Items.Length-1)/PageSize;
            page = Math.Clamp(page + (part == Part.Next ? 1 : -1),0,last);
            return;
        }
        controls.Refresh();
        if ((!controls.Ready && part != Part.Steam) || session != controls.Session)
        {
            Cancel();
            Notice("请在当前经营画面重新选择");
            return;
        }
        if (part == Part.Cheats)
        {
            pending = controls.Cheats ? Risk.ExitAndUnblock : Risk.EnableCheats;
            return;
        }
        if (part == Part.Steam)
        {
            pending = controls.BlockSteam ? Risk.Unblock : Risk.Block;
            return;
        }
        if (edit != null)
        {
            if (part == Part.Apply)
            {
                if (!edit.Available) { Cancel(); return; }
                if (edit.Kind == ControlKind.Factor)
                {
                    if (!int.TryParse(input, out int factor) || factor < 1 || factor > edit.Max)
                    { Notice($"请输入 1 至 {edit.Max}"); return; }
                    edit.Value = factor;
                    Cancel();
                    return;
                }
                long? amount = null;
                if (edit.Kind == ControlKind.Amount)
                {
                    if (!long.TryParse(input, out long number) || number < 0 || number > Max)
                    { Notice($"数值范围 0 至 {Max:N0}"); return; }
                    amount = number;
                }
                var action = edit;
                Cancel();
                try { Notice(controls.Execute(action, amount)); }
                catch (Exception ex) { log(ex.ToString()); Notice("操作未完成，请查看模组日志"); }
                controls.Refresh();
                return;
            }
            return;
        }
        if (group < 0 || part < Part.Row || part >= Part.More+10) return;
        int row = (part-Part.Row)%10 + Offset(Section);
        if (row >= Section.Items.Length) return;
        var item = Section.Items[row];
        if (!item.Available) { Notice("该功能在当前游戏中不可用"); return; }
        message = "";
        if (item.Kind == ControlKind.Switch || item.Max == 2) { item.Value = item.Enabled ? 1 : 2; return; }
        if (part >= Part.More)
        {
            item.Value = Steps.Where(n => n > item.Value && n <= item.Max).DefaultIfEmpty(item.Value).First();
            return;
        }
        if (part >= Part.Less)
        {
            item.Value = Steps.Where(n => n < item.Value).DefaultIfEmpty(1).Last();
            return;
        }
        edit = item;
        replace = true;
        input = item.Kind == ControlKind.Factor ? item.Value.ToString() : controls.Current(item).ToString();
    }

    private void Button(Surface s, Part part, int x, int y, int w, int h, string text, bool lit = false, bool enabled = true)
    {
        if (enabled) targets.Add((x,y,w,h,part));
        bool hot = enabled && Hover == part;
        s.Box(x,y,w,h,lit ? hot ? 0xFFFFFFFF : 0xFFE2E2E2 : hot ? 0xFF505050 : 0xFF313131, 9);
        s.Text(text,x,y,14,!enabled ? 0xFF878787 : lit ? Dark : White,true,h,w);
    }

    public void Paint(Surface s)
    {
        targets.Clear();
        s.Bottom = Height;
        s.ResetClip();
        s.Clear();
        int height = VisibleHeight;
        for (int i = 5; i > 0; i--)
            s.Box(Edge-i, Edge+2-i, Width-2*Edge+2*i, height-2*Edge+2*i, 0x11000000, Radius+i);
        s.Box(7,7,330,height-14,0xFF575757,Radius);
        s.Box(8,8,328,height-16,Dark,Radius-1);
        s.Box(9,9,326,44,0xFF292929,Radius-2);
        if (height > 62) s.Box(9,33,326,Math.Min(20,height-62),0xFF292929);
        for (int i = 0; i < 3; i++)
        {
            int y = 24+i*6;
            s.Box(25,y,18,1.5f,Muted,.75f);
            s.Box(i == 1 ? 35 : 28,y-2,4,5.5f,White,2);
        }
        s.Text("模组设置菜单",54,9,16,White,true,44);
        int count = enabledCount;
        s.Text($"已启用 {count}",190,9,12,count > 0 ? White : Muted,false,44);
        s.Box(259,16,29,29,Hover == Part.Minimize ? 0xFF585858 : 0xFF383838,14.5f);
        s.Box(267,30,13,1.5f,White,.75f);
        if (Minimized) s.Box(273,24,1.5f,13,White,.75f);
        s.Box(294,16,29,29,Hover == Part.Close ? 0xFF585858 : 0xFF383838,14.5f);
        s.Text("×",294,16,20,White,false,29,29);
        if (height <= 62) { s.Upload(); return; }
        s.Bottom = height - 14;
        s.ResetClip();
        s.Text(controls.Status,25,64,13,White,true);
        if (Warning)
        {
            s.Box(20,92,304,29,0xFF982D32,8);
            s.Text("拦截失败，Steam 成就仍可能解锁",31,96,14,0xFFFFFFFF,true);
        }
        if (controls.SaveFailed)
        {
            s.Box(20,Top-34,304,29,0xFF982D32,8);
            s.Text("屏蔽设置未保存，重启后请核对",31,Top-30,14,White,true);
        }
        if (Confirming) DrawRisk(s);
        else if (edit == null || Typing)
        {
            Button(s,Part.Stop,238,58,84,30,"全部关闭",false,count > 0);
            ListGroups(s);
        }
        else Editor(s,edit,Top-94);

        int footer = FullHeight - 56;
        s.Box(25,footer,294,1,0xFF333333);
        s.Text("开关菜单",25,footer+15,13,Muted);
        int right = 319;
        foreach (var key in Shortcut.Split(" + ").Reverse())
        {
            int width = key switch { "Shift" => 43, "Ctrl" => 37, "Alt" => 31, _ => key.Length == 3 ? 37 : 30 };
            right -= width;
            s.Box(right,footer+13,width,24,0xFF484848,7);
            s.Box(right+1,footer+14,width-2,21,0xFF2A2A2A,6);
            s.Text(key,right,footer+13,12,White,true,24,width);
            right -= 4;
        }
        s.Upload();
    }

    private void DrawRisk(Surface s)
    {
        var (title, first, second, third, action) = pending switch
        {
            Risk.EnableCheats when controls.BlockSteam => ("开启作弊模式？", "将保留现有的 Steam 成就屏蔽。",
                "屏蔽可能不完整，成就仍可能解锁。", "作弊进度可能随存档保留。", "确认开启"),
            Risk.EnableCheats => ("开启作弊模式？", "默认允许解锁 Steam 成就。",
                "作弊进度可能随存档保留。", "如需屏蔽，请在使用作弊功能前开启。", "确认开启"),
            Risk.Block => ("屏蔽 Steam 成就？", "屏蔽可能不完整，成就仍可能解锁。",
                "重启后仍屏蔽此副本的所有存档。", "解除屏蔽后可能补发成就。", "确认屏蔽"),
            Risk.Unblock => ("解除 Steam 成就屏蔽？", "可能一次性解锁大量 Steam 成就。",
                "游戏可能重新检查已达成的条件。", "再次屏蔽不会撤销已解锁的成就。", "解除屏蔽"),
            Risk.ExitAndUnblock => ("关闭作弊并解除屏蔽？", "可能一次性解锁大量 Steam 成就。",
                "退出作弊模式会恢复成就提交。", "此前保存的作弊进度仍会保留。", "关闭并解除"),
            _ => throw new InvalidOperationException()
        };
        s.Text(title,24,Top+3,18,White,true);
        s.Box(20,Top+42,304,108,0xFF392928,12);
        s.Box(20,Top+54,3,84,0xFFFF9283,1.5f);
        s.Text(first,33,Top+56,14,0xFFFFB1A5,true);
        s.Text(second,33,Top+87,13,White);
        s.Text(third,33,Top+113,13,White);
        Button(s,Part.Cancel,20,Top+170,148,38,"取消");
        Button(s,Part.Confirm,176,Top+170,148,38,action,true);
    }

    private void Toggle(Surface s, Part id, int y, string label)
    {
        targets.Add((20,y,304,35,id));
        s.Box(20,y,304,35,Hover == id ? 0xFF414141 : 0xFF2C2C2C,9);
        s.Text(label,35,y,14,White,true,35);
        Switch(s,y,id == Part.Cheats ? cheatSlide : steamSlide);
    }

    private static void Switch(Surface s, int y, float slide)
    {
        s.Box(268,y+6,45,23,0xFF535353,12);
        s.Box(268,y+6,45,23,((uint)(slide*255)<<24) | 0xF6F6F6,12);
        s.Box(271+22*slide,y+9,17,17,slide > .5f ? Dark : White,9);
    }

    private void Pager(Surface s, int y, int pages)
    {
        Button(s,Part.Previous,20,y,90,29,"上一页",false,page > 0);
        s.Text($"{page+1} / {pages}",110,y,13,Muted,false,29,124);
        Button(s,Part.Next,234,y,90,29,"下一页",false,page+1 < pages);
    }

    private void ListGroups(Surface s)
    {
        int y = Top;
        Toggle(s,Part.Cheats,y,"作弊模式");
        y += Header;
        if (ShowSteam)
        {
            Toggle(s,Part.Steam,y,"屏蔽 Steam 成就");
            y += Header;
        }
        string hint = controls.Cheats ? "点击倍率可键盘输入，1 倍即关闭" : "勾选启用 2 倍，取消恢复 1 倍";
        if (Hover == Part.Cheats) hint = "关闭后恢复普通上限，已产生的变化保留";
        if (Hover == Part.Steam) hint = !controls.BlockSteam ? "当前允许解锁 Steam 成就" :
            Warning ? "屏蔽未完全生效，成就仍可能解锁" : "正在屏蔽 Steam 成就提交";
        for (int n = 0; n < (controls.Cheats ? controls.Groups.Length : 1); n++)
        {
            var section = controls.Cheats ? controls.Groups[n] : controls.Normal;
            if (controls.Cheats)
            {
                int total = section.Items.Count(i => i.Enabled);
                bool expanded = n == group;
                targets.Add((20,y,304,35,Part.Group+n));
                s.Box(20,y,304,35,expanded ? 0xFFDFDFDF : Hover == Part.Group+n ? 0xFF464646 : 0xFF303030,10);
                uint ink = expanded ? Dark : White;
                s.Text(expanded ? "−" : "+",28,y,16,ink,true,35,20);
                s.Text(section.Title,58,y,14,ink,true,35);
                if (section.ShowZoom)
                    s.Text($"{section.Items[0].Value}×  ·  {Zoom}%",217,y,13,ink,true,35,100);
                else s.Text($"{total} / {section.Items.Length}",265,y,13,ink,true,35,52);
                y += Header;
                if ((int)body[n] == 0) continue;
            }
            int start = y, firstTarget = targets.Count;
            int reveal = controls.Cheats ? (int)body[n] : Rows(section);
            s.Clip(y,reveal);
            int offset = Offset(section);
            int count = Paged(section) ? Math.Min(PageSize,section.Items.Length-offset) : section.Items.Length;
            for (int i = 0; i < count; i++, y += Row)
            {
                var item = section.Items[offset+i];
                if (item == section.DividerBefore)
                {
                    s.Box(35,y+2,274,.75f,0xFF464646);
                    y += 8;
                }
                bool hot = (!controls.Cheats || group == n) &&
                    (Hover == Part.Row+i || Hover == Part.Less+i || Hover == Part.More+i);
                bool ready = item.Available && controls.Ready;
                if (hot) hint = controls.Cheats ? item.Hint : item.Max == 2 ? "勾选启用 2 倍，取消恢复 1 倍" : $"点击倍率可输入 1 至 {item.Max}";
                if (hot || item.Enabled) s.Box(20,y,304,35,hot ? 0xFF343434 : 0xFF252525,9);
                if (item.Enabled) s.Box(24,y+10,3,15,White,1.5f);
                s.Text(item.Label,35,y,14,ready ? White : Muted,item.Enabled,35);
                if (!ready) { s.Text(controls.Ready ? "不可用" : "待进入",263,y+8,12,Muted); continue; }
                if (item == edit && Typing)
                {
                    int x = item.Kind == ControlKind.Amount ? 109 : 188;
                    s.Box(x,y+2,281-x,30,White,7);
                    s.Box(x+1,y+3,279-x,28,replace ? 0xFF494949 : Dark,6);
                    string shown = replace ? input : input + "|";
                    s.Text(shown,x+6,y+6,input.Length > 16 ? 12 : 14,White,true);
                    targets.Add((x,y+2,281-x,30,Part.Field));
                    Button(s,Part.Apply,285,y+2,32,30,"✓",true);
                    continue;
                }
                if (item.Kind == ControlKind.Factor && item.Max == 2)
                {
                    s.Text("2×",242,y+7,14,item.Enabled ? White : Muted,true);
                    s.Box(289,y+6,23,23,item.Enabled ? White : 0xFF878787,6);
                    float fill = switches[item];
                    s.Box(290,y+7,21,21,Dark,5);
                    if (fill > 0)
                    {
                        s.Box(300.5f-10.5f*fill,y+17.5f-10.5f*fill,21*fill,21*fill,White,5);
                        if (fill > .7f) s.Text("✓",293,y+5,16,Dark,true);
                    }
                }
                else if (item.Kind == ControlKind.Factor)
                {
                    Button(s,Part.Less+i,187,y+2,32,30,"−",false,item.Value>1);
                    Button(s,Part.Row+i,222,y+2,60,30,$"{item.Value}×",item.Enabled);
                    Button(s,Part.More+i,285,y+2,32,30,"+",false,item.Value<Math.Min(item.Max,Steps[^1]));
                }
                else if (item.Kind == ControlKind.Switch)
                {
                    Switch(s,y,switches[item]);
                }
                else Button(s,Part.Row+i,236,y+2,81,30,item.Kind == ControlKind.Amount ? "输入" : "查看");
                targets.Add((20,y,item.Kind == ControlKind.Factor && item.Max > 2 ? 164 : 304,35,Part.Row+i));
            }
            if (Paged(section)) Pager(s,y,(section.Items.Length+PageSize-1)/PageSize);
            if (section.ShowZoom)
            {
                if (Hover is Part.Minus or Part.Reset or Part.Plus) hint = "点击百分比恢复 100%";
                s.Text("界面缩放",35,y,14,White,false,35);
                Button(s,Part.Minus,187,y+2,32,30,"−",false,Zoom > 70);
                Button(s,Part.Reset,222,y+2,60,30,$"{Zoom}%");
                Button(s,Part.Plus,285,y+2,32,30,"+",false,Zoom < 150);
            }
            s.ResetClip();
            y = start + reveal;
            for (int i = targets.Count-1; i >= firstTarget; i--)
                if ((controls.Cheats && n != group) || targets[i].Y + targets[i].H > y)
                    targets.RemoveAt(i);
        }
        if (controls.Cheats && (int)summary > 0)
        {
            s.Clip(y,(int)summary);
            int index = 0;
            s.Text("当前持续效果",25,y+5,14,White,true);
            bool pages = controls.Groups.Length > 4 && enabledCount > SummarySize;
            var effects = controls.Items.Where(i => i.Enabled);
            if (pages) effects = effects.Skip(page*SummarySize).Take(SummarySize);
            foreach (var option in effects)
            {
                int left = 20 + index%2*156, top = y+34 + index/2*32;
                int width = index == enabledCount-1 && index%2 == 0 ? 304 : 148;
                s.Box(left,top,width,26,0xFF303030,8);
                s.Text(option.Label,left+10,top+4,12,White);
                string value = option.Kind == ControlKind.Factor ? $"{option.Value}×" : "开启";
                s.Text(value,left+width-12-value.Length*(option.Kind == ControlKind.Factor ? 8 : 12),top+4,12,White,true);
                index++;
            }
            if (pages && group < 0 && summary >= 194) Pager(s,y+165,(enabledCount+SummarySize-1)/SummarySize);
            if (index == 0) s.Text(message.Length > 0 ? message : "暂未启用，展开上方分组可调整",25,y+35,13,Muted);
            s.ResetClip();

        }
        if (Typing) hint = edit!.Kind == ControlKind.Amount ? "回车确认数值并随游戏保存，Esc 取消" :
            $"输入 1 至 {Max}，回车确认，Esc 取消";
        if (!SummaryOnly) s.Text(message.Length > 0 ? message : hint,26,FullHeight-88,13,Muted);

    }

    private void Editor(Surface s, Option item, int offset)
    {
        s.Text(item.Label,26,offset+98,18,White,true);
        s.Text(controls.Cheats ? item.Hint : $"普通模式最高 {item.Max} 倍",26,offset+129,13,Muted);
        s.Box(22,offset+167,300,126,0xFF292929,14);
        s.Text("确认补充",38,offset+185,14,Muted);
        s.Text(controls.Preview(item),38,offset+216,19,White,true);
        s.Text("操作结果会随游戏存档保留",26,offset+322,14,White);
        s.Text("关闭持续效果不会撤回本次修改",26,offset+349,13,Muted);
        Button(s,Part.Cancel,22,offset+380,144,38,"取消");
        Button(s,Part.Apply,174,offset+380,148,38,"确认修改",true);
    }
}
