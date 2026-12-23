using OneZzz;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;

static class Program
{
    static int count;
    static void Check(bool value, string label) { if (!value) throw new Exception(label); count++; }
    static void Reject(Action action, string label)
    {
        try { action(); } catch (ArgumentException) { count++; return; } catch (InvalidOperationException) { count++; return; }
        throw new Exception(label);
    }

    static void Main()
    {
        string output = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../study-checks"));
        Directory.CreateDirectory(output);
        try
        {
            using (var demo = new StudyDemoStore(false)) Run(demo);
            using (var sqlite = new SqliteStore(Path.Combine(output, $"study-{Guid.NewGuid():N}.db"))) Run(sqlite);
            count += PersistenceChecks.Run(output);
            Preferences(output);
            File.WriteAllText(Path.Combine(output, "result.txt"), $"课程存储与偏好设置：{count} 项检查通过。\n");
            Console.WriteLine($"课程存储与偏好设置：{count} 项检查通过。");
        }
        catch (Exception ex) { File.WriteAllText(Path.Combine(output, "result.txt"), ex.ToString()); throw; }
    }

    static void Run(IStudyStore store)
    {
        Check(store.GetCourses().Count == 0 && store.GetStudyRecords().Count == 0, "空库");
        Check(store.GetStudyStats().TotalSeconds == 0 && store.GetStudyStats().Courses.Count == 0, "空库统计");
        var course = store.SaveCourse(new() { Id = "systems", Name = "  CSAPP  ", Subject = " 计算机 ", Chapter = " 第一章 ", Notes = " 笔记 " });
        Check(course.Name == "CSAPP" && course.Subject == "计算机" && course.Chapter == "第一章" && course.Notes == "笔记", "规范化空白");
        Check(store.GetCourses("csapp").Count == 1 && store.GetCourses("第一章").Count == 1 && store.GetCourses("笔记").Count == 1, "搜索课程及笔记");
        Check(store.GetCourses("missing").Count == 0 && store.GetCourses(" ").Count == 1, "搜索空词");
        Reject(() => store.SaveCourse(new() { Name = "csapp", Subject = "计算机" }), "同分类同名忽略大小写拒绝");
        Reject(() => store.SaveCourse(new() { Name = "  " }), "空课程名拒绝");
        Reject(() => store.SaveCourse(course with { Id = " " }), "空课程ID拒绝");
        var other = store.SaveCourse(new() { Id = "english", Name = "CSAPP", Subject = "英语" });
        Check(store.GetCourses().Count == 2, "不同分类允许同名");
        course = store.SaveCourse(course with { Name = "计算机系统", Chapter = "第二章" });
        Check(store.GetCourses().Count == 2 && store.GetCourses().Single(c => c.Id == course.Id).Chapter == "第二章", "课程按ID更新");
        var defaults = store.SaveCourse(new() { Id = "default", Name = "默认", Subject = " " });
        Check(defaults.Subject == "计算机", "分类默认计算机");
        store.DeleteCourse(defaults.Id); store.DeleteCourse("missing");
        Check(store.GetCourses().Count == 2, "删除空课程与不存在ID");

        var day = new DateOnly(2026, 10, 24);
        StudyRecord Row(string id, string courseId, int days, long seconds, StudyMethod method = StudyMethod.Manual) => new() { Id = id, CourseId = courseId, Date = day.AddDays(days), Seconds = seconds, Method = method };
        var saved = store.SaveStudyRecords([Row("today", course.Id, 0, 1800, StudyMethod.Timer), Row("same-day", course.Id, 0, 900), Row("week", course.Id, -4, 3600), Row("month", other.Id, -23, 7200), Row("old", other.Id, -54, 18000), Row("future", course.Id, 1, 600)]);
        Check(saved.Count == 6 && store.GetStudyRecords().Count == 6, "整批保存");
        Check(store.GetStudyRecords(new(course.Id)).Count == 4, "按课程过滤");
        Check(store.GetStudyRecords(new(From: day, To: day)).Count == 2, "日期闭区间含同日多段");
        Check(store.GetStudyRecords(new(course.Id, day.AddDays(-4), day)).Count == 3, "课程日期联合过滤");
        Check(store.GetStudyRecords(new("missing")).Count == 0, "未知课程筛选为空");
        Check(store.GetStudyRecords()[0].Id == "future", "记录按日期倒序");
        Reject(() => store.GetStudyRecords(new(From: day, To: day.AddDays(-1))), "倒置日期区间拒绝");
        var stats = store.GetStudyStats(day);
        Check(stats.TotalSeconds == 32100 && stats.Courses[course.Id] == 6900 && stats.Courses[other.Id] == 25200, "累计与课程时长精确到秒");
        Check(stats.TodaySeconds == 2700 && stats.WeekSeconds == 6300 && stats.MonthSeconds == 13500, "今日周一至今月初至今排除未来");
        var weekStart = store.GetStudyStats(new DateOnly(2026, 10, 19));
        Check(weekStart.WeekSeconds == 0 && weekStart.MonthSeconds == 7200, "周一统计不会包含之后记录");
        var nextMonth = store.GetStudyStats(new DateOnly(2026, 11, 1));
        Check(nextMonth.TodaySeconds == 0 && nextMonth.MonthSeconds == 0, "跨月边界");
        Check(store.GetStudyRecords().Single(r => r.Id == "today").Method == StudyMethod.Timer, "计时来源保留");
        store.SaveStudyRecords([Row("today", course.Id, 0, 2000) with { Chapter = " 新章 ", Notes = " 复习 " }]);
        Check(store.GetStudyRecords().Count == 6 && store.GetStudyStats(day).TodaySeconds == 2900, "同ID更新不重复累计");
        Check(store.GetStudyRecords().Single(r => r.Id == "today") is { Chapter: "新章", Notes: "复习", Method: StudyMethod.Manual }, "更新章节笔记与来源");
        Reject(() => store.DeleteCourse(course.Id), "有记录课程禁止删除");
        Check(store.GetCourses().Any(c => c.Id == course.Id), "拒绝删除后课程保留");
        Reject(() => store.SaveStudyRecords([]), "空批拒绝");
        Reject(() => store.SaveStudyRecords([Row("bad", "missing", 0, 100)]), "不存在课程拒绝");
        Reject(() => store.SaveStudyRecords([Row("bad", course.Id, 0, 0)]), "零秒拒绝");
        Reject(() => store.SaveStudyRecords([Row("bad", course.Id, 0, -1)]), "负秒拒绝");
        Reject(() => store.SaveStudyRecords([Row("bad", course.Id, 0, 86401)]), "超过一天拒绝");
        Reject(() => store.SaveStudyRecords([Row("bad", course.Id, 0, long.MaxValue)]), "溢出输入拒绝");
        Reject(() => store.SaveStudyRecords([Row("bad", course.Id, 0, 100) with { Date = default }]), "默认日期拒绝");
        Reject(() => store.SaveStudyRecords([Row("bad", course.Id, 0, 100, (StudyMethod)42)]), "无效来源拒绝");
        Reject(() => store.SaveStudyRecords([Row(" ", course.Id, 0, 100)]), "空记录ID拒绝");
        Reject(() => store.SaveStudyRecords([Row("double", course.Id, 0, 100), Row("double", course.Id, 0, 200)]), "批内重复ID拒绝");
        long before = store.GetStudyStats(day).TotalSeconds;
        Reject(() => store.SaveStudyRecords([Row("today", course.Id, 0, 50), Row("new", course.Id, 0, 70), Row("bad", "missing", 0, 80)]), "整批非法拒绝");
        Check(store.GetStudyStats(day).TotalSeconds == before && store.GetStudyRecords().All(r => r.Id != "new"), "校验失败不部分覆盖或插入");
        store.SaveStudyRecords([Row("min", course.Id, 0, 1), Row("max", course.Id, 0, 86400)]);
        Check(store.GetStudyRecords().Count == 8, "时长上下界有效");
        store.DeleteStudyRecord("min"); store.DeleteStudyRecord("max"); store.DeleteStudyRecord("missing");
        Check(store.GetStudyStats(day).TotalSeconds == before, "删除精确扣减并允许不存在ID");
        store.SaveStudyRecords([Row("old", course.Id, -54, 18000)]);
        Check(store.GetStudyStats(day).Courses[other.Id] == 7200 && store.GetStudyStats(day).Courses[course.Id] == before - 7200, "记录可按ID换课程");
        foreach (var record in store.GetStudyRecords(new(course.Id))) store.DeleteStudyRecord(record.Id);
        store.DeleteCourse(course.Id);
        Check(store.GetCourses().Count == 1 && store.GetStudyStats(day).TotalSeconds == 7200, "先删除记录再删除课程");
        var snapshot = store.GetCourses(); store.SaveCourse(new() { Name = "新课" });
        Check(snapshot.Count == 1 && store.GetCourses().Count == 2, "返回列表独立快照");

        using var demo = new StudyDemoStore();
        var demoStats = demo.GetStudyStats();
        Check(demo.GetCourses().Count == 5 && demo.GetStudyRecords().Count == 15, "演示课程和记录");
        Check(demoStats.TotalSeconds == 1470 * 60 && demoStats.TodaySeconds == 45 * 60, "演示累计24小时30分今日45分");
        Check(demo.GetCourses().Select(c => c.Subject).Distinct().Count() == 3 && demo.GetCourses().All(c => demoStats.Courses[c.Id] > 0), "演示三分类每课有时长");
        Check(demo.GetStudyRecords().All(r => r.Date <= DateOnly.FromDateTime(DateTime.Today)), "演示无未来记录");
        long originalTotal = demoStats.TotalSeconds;
        var removed = demo.GetCourses().First();
        int removedCount = demo.GetStudyRecords(new(removed.Id)).Count;
        Reject(() => demo.DeleteCourse(removed.Id), "默认删除仍保护演示学习记录");
        Check(demo.GetStudyRecords().Count == 15 && demo.GetStudyStats().TotalSeconds == originalTotal, "默认删除失败不改变记录与统计");
        demo.DeleteCourse(removed.Id, true);
        Check(demo.GetCourses().Count == 4 && demo.GetCourses().All(c => c.Id != removed.Id), "确认后删除课程");
        Check(demo.GetStudyRecords().Count == 15 - removedCount && demo.GetStudyRecords(new(removed.Id)).Count == 0, "确认后级联删除本课程记录");
        var remaining = demo.GetStudyStats();
        Check(remaining.TotalSeconds == originalTotal - demoStats.Courses[removed.Id] && !remaining.Courses.ContainsKey(removed.Id), "级联删除统计精确扣减");
        Check(demo.GetCourses().All(c => remaining.Courses[c.Id] == demoStats.Courses[c.Id]), "级联删除不影响其他课程时长");
        demo.DeleteCourse("missing", true);
        Check(demo.GetCourses().Count == 4 && demo.GetStudyStats().TotalSeconds == remaining.TotalSeconds, "级联删除未知课程无影响");
    }

    static void Preferences(string output)
    {
        string directory = Path.Combine(output, $"preferences-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "interface.json");
        var settings = new UiPreferences(path);
        Check(settings.Motto == UiPreferences.DefaultMotto && settings.StudyMotto == UiPreferences.DefaultStudyMotto, "缺文件使用两个默认座右铭");
        settings.SaveStudyMotto("  把每天的时间，变成自己的力量。  ");
        Check(settings.StudyMotto == "把每天的时间，变成自己的力量。" && settings.Motto == UiPreferences.DefaultMotto, "学习座右铭独立更新并去空白");
        settings.SaveMotto("  每一步都算数。 ");
        Check(settings.Motto == "每一步都算数。" && settings.StudyMotto == "把每天的时间，变成自己的力量。", "刷题座右铭不覆盖学习座右铭");
        var reloaded = new UiPreferences(path);
        Check(reloaded.Motto == settings.Motto && reloaded.StudyMotto == settings.StudyMotto, "两个字段独立持久化");
        Check(!File.ReadAllBytes(path).Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }), "设置保存为无BOM UTF8");
        string original = File.ReadAllText(path);
        Reject(() => settings.SaveMotto(" "), "空刷题座右铭拒绝");
        Reject(() => settings.SaveStudyMotto(new string('长', 41)), "超过40字符学习座右铭拒绝");
        Reject(() => settings.SaveStudyMotto(null!), "空学习座右铭拒绝");
        Check(File.ReadAllText(path) == original && settings.Motto == reloaded.Motto && settings.StudyMotto == reloaded.StudyMotto, "验证失败不改文件和内存");
        settings.SaveStudyMotto(new string('字', 40));
        Check(new UiPreferences(path).StudyMotto.Length == 40, "40字符边界可保存");

        File.WriteAllText(path, "{\"Motto\":\"旧版刷题座右铭\"}", Encoding.UTF8);
        var legacy = new UiPreferences(path);
        Check(legacy.Motto == "旧版刷题座右铭" && legacy.StudyMotto == UiPreferences.DefaultStudyMotto, "兼容旧版单字段JSON");
        legacy.SaveStudyMotto("学有所获。");
        Check(new UiPreferences(path).Motto == "旧版刷题座右铭" && new UiPreferences(path).StudyMotto == "学有所获。", "旧版文件保存学习座右铭保留刷题字段");
        File.WriteAllText(path, "{\"Motto\":\"刷题\",\"StudyMotto\":\"学习\",\"Future\":{\"count\":12,\"enabled\":true,\"tags\":[\"甲\",null]},\"Scale\":1.25,\"Extra\":null}", Encoding.UTF8);
        var extra = new UiPreferences(path);
        var unknown = JsonNode.Parse(File.ReadAllText(path))!;
        Check(extra.Motto == "刷题" && extra.StudyMotto == "学习", "非字符串未知字段不会破坏已知字段加载");
        extra.SaveMotto("攻克");
        var first = JsonNode.Parse(File.ReadAllText(path))!;
        Check(JsonNode.DeepEquals(first["Future"], unknown["Future"]) && JsonNode.DeepEquals(first["Scale"], unknown["Scale"]) && first.AsObject().ContainsKey("Extra"), "保存刷题座右铭保留对象数字数组空值未知字段");
        Check(first["StudyMotto"]!.GetValue<string>() == "学习", "保存刷题座右铭保留学习字段");
        extra.SaveStudyMotto("积累");
        var second = JsonNode.Parse(File.ReadAllText(path))!;
        Check(JsonNode.DeepEquals(second["Future"], unknown["Future"]) && second["Motto"]!.GetValue<string>() == "攻克", "保存学习座右铭保留未知字段和刷题字段");
        var concurrent = new UiPreferences(path);
        extra.SaveMotto("外部更新");
        concurrent.SaveStudyMotto("另一窗口更新");
        Check(new UiPreferences(path).Motto == "外部更新" && concurrent.Motto == "外部更新", "保存前重读磁盘保留另一实例更新");

        File.WriteAllText(path, "{broken json", Encoding.UTF8);
        var broken = new UiPreferences(path);
        Check(broken.Motto == UiPreferences.DefaultMotto && broken.StudyMotto == UiPreferences.DefaultStudyMotto, "坏JSON回退默认");
        broken.SaveStudyMotto("修复后可保存");
        Check(new UiPreferences(path).StudyMotto == "修复后可保存" && new UiPreferences(path).Motto == UiPreferences.DefaultMotto, "坏JSON可重新保存");
        File.WriteAllText(path, "{\"Motto\":42,\"StudyMotto\":\"独立有效\"}", Encoding.UTF8);
        Check(new UiPreferences(path).Motto == UiPreferences.DefaultMotto && new UiPreferences(path).StudyMotto == "独立有效", "单字段类型错误独立回退");
        File.WriteAllText(path, "[]", Encoding.UTF8);
        Check(new UiPreferences(path).StudyMotto == UiPreferences.DefaultStudyMotto, "非对象JSON回退");
        File.WriteAllText(path, "{\"Motto\":\"   \",\"StudyMotto\":\"" + new string('长', 41) + "\"}", Encoding.UTF8);
        Check(new UiPreferences(path).Motto == UiPreferences.DefaultMotto && new UiPreferences(path).StudyMotto == UiPreferences.DefaultStudyMotto, "已存空白和过长字段回退");

        var atomic = new UiPreferences(path);
        atomic.SaveMotto("写入前"); atomic.SaveStudyMotto("学习前");
        File.Delete(path); Directory.CreateDirectory(path);
        bool failed = false;
        try { atomic.SaveStudyMotto("不应更新"); } catch (IOException) { failed = true; } catch (UnauthorizedAccessException) { failed = true; }
        Check(failed && atomic.Motto == "写入前" && atomic.StudyMotto == "学习前", "文件系统保存失败不更新内存");
        Check(!Directory.EnumerateFiles(Path.Combine(directory, "tmp")).Any(), "保存无遗留临时文件");
        string lockedPath = Path.Combine(directory, "locked.json");
        var locked = new UiPreferences(lockedPath);
        locked.SaveMotto("保持原文件"); locked.SaveStudyMotto("保持原学习");
        string beforeWrite = File.ReadAllText(lockedPath);
        using (var handle = new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            failed = false;
            try { locked.SaveMotto("替换不成功"); } catch (IOException) { failed = true; } catch (UnauthorizedAccessException) { failed = true; }
            Check(failed && locked.Motto == "保持原文件" && locked.StudyMotto == "保持原学习", "原子替换失败不改内存");
        }
        Check(File.ReadAllText(lockedPath) == beforeWrite, "原子替换失败保留原文件完整内容");
        Check(!Directory.EnumerateFiles(Path.Combine(directory, "tmp")).Any(), "原子替换失败清理暂存文件");

        string orderPath = Path.Combine(directory, "course-order.json");
        var ordered = new UiPreferences(orderPath);
        Check(ordered.CourseOrder.Count == 0, "缺失课程顺序默认空");
        ordered.SaveMotto("刷题顺序前"); ordered.SaveStudyMotto("学习顺序前");
        ordered.SaveCourseOrder(["course-b", "course-a", "course-b", "course-c"]);
        Check(ordered.CourseOrder.SequenceEqual(new[] { "course-b", "course-a", "course-c" })
            && new UiPreferences(orderPath).CourseOrder.SequenceEqual(ordered.CourseOrder), "课程ID按顺序去重保存与重开");
        Check(ordered.Motto == "刷题顺序前" && ordered.StudyMotto == "学习顺序前", "保存课程顺序保留两个座右铭");
        ordered.SaveMotto("刷题顺序后"); ordered.SaveStudyMotto("学习顺序后");
        Check(new UiPreferences(orderPath).CourseOrder.SequenceEqual(new[] { "course-b", "course-a", "course-c" }), "保存座右铭不覆盖课程顺序");
        string orderBefore = File.ReadAllText(orderPath);
        Reject(() => ordered.SaveCourseOrder(["course-b", " "]), "空白课程ID拒绝");
        Reject(() => ordered.SaveCourseOrder(["course-b", null!]), "空课程ID拒绝");
        Reject(() => ordered.SaveCourseOrder(null!), "空课程顺序集合拒绝");
        Check(File.ReadAllText(orderPath) == orderBefore && ordered.CourseOrder.SequenceEqual(new[] { "course-b", "course-a", "course-c" }),
            "课程顺序校验失败不改文件和内存");
        var orderObject = JsonNode.Parse(orderBefore)!.AsObject();
        orderObject["Future"] = new JsonObject { ["enabled"] = true, ["items"] = new JsonArray("甲", 12, null) };
        File.WriteAllText(orderPath, orderObject.ToJsonString(), Encoding.UTF8);
        ordered.SaveCourseOrder(["course-c", "course-b"]);
        Check(JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText(orderPath))!["Future"], orderObject["Future"]), "课程顺序保存保留未知对象字段");
        var anotherOrder = new UiPreferences(orderPath);
        ordered.SaveCourseOrder(["course-a", "course-c"]);
        anotherOrder.SaveMotto("另一实例刷题");
        Check(anotherOrder.CourseOrder.SequenceEqual(new[] { "course-a", "course-c" }), "另一实例保存座右铭前重读最新顺序");
        ordered.SaveCourseOrder(["course-c", "course-a"]);
        Check(new UiPreferences(orderPath).Motto == "另一实例刷题", "旧实例保存顺序保留另一实例的座右铭");
        orderBefore = File.ReadAllText(orderPath);
        using (var handle = new FileStream(orderPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            failed = false;
            try { ordered.SaveCourseOrder(["course-b"]); } catch (IOException) { failed = true; } catch (UnauthorizedAccessException) { failed = true; }
            Check(failed && ordered.CourseOrder.SequenceEqual(new[] { "course-c", "course-a" }), "课程顺序原子替换失败保留内存");
        }
        Check(File.ReadAllText(orderPath) == orderBefore && !Directory.EnumerateFiles(Path.Combine(directory, "tmp")).Any(), "课程顺序替换失败保留文件且清理临时文件");
        foreach (string invalid in new[] { "42", "{}", "\"course-a\"", "null", "[\"course-a\",null]", "[\"course-a\",12]", "[\"course-a\",{}]", "[\"course-a\",\" \"]" })
        {
            File.WriteAllText(orderPath, "{\"Motto\":\"独立有效\",\"CourseOrder\":" + invalid + "}", Encoding.UTF8);
            var invalidOrder = new UiPreferences(orderPath);
            Check(invalidOrder.CourseOrder.Count == 0 && invalidOrder.Motto == "独立有效", "坏类型或非法课程顺序安全回退");
        }
        ordered.SaveCourseOrder([]);
        Check(ordered.CourseOrder.Count == 0 && new UiPreferences(orderPath).CourseOrder.Count == 0, "允许清空自定义顺序恢复默认");
    }
}
