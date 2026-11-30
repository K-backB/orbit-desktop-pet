using System;

namespace OrbitDesktop
{
    internal sealed class DialoguePool
    {
        private readonly string[] lines;
        private int lastIndex = -1;

        internal DialoguePool(params string[] lines) { this.lines = lines; }

        internal string Next(Random random)
        {
            if (lastIndex < 0)
                lastIndex = random.Next(lines.Length);
            else
                lastIndex = (lastIndex + 1 + random.Next(lines.Length - 1)) % lines.Length;
            return lines[lastIndex];
        }
    }

    internal sealed class PetDialogue
    {
        internal readonly DialoguePool Idle = new DialoguePool(
            "我刚给天线抛了个光。", "桌面上的云，怎么比窗外的还多？", "今天就在这个角落充会儿电。",
            "你忙你的，我在这儿看一会儿。", "我试过数图标，后来把文件夹也算进去了。");

        internal readonly DialoguePool Hungry = new DialoguePool(
            "电量有点低，能来一块电池吗？", "指示灯开始打哈欠了。");

        internal readonly DialoguePool Fed = new DialoguePool(
            "电池装好了，灯也亮起来啦。", "谢谢！这一格电够我走好几圈。");

        internal readonly DialoguePool Greeting = new DialoguePool(
            "嗨，我收到你的信号了。", "天线在线，小轨也在。", "你刚好抓到我眨眼。");

        internal readonly DialoguePool Departure = new DialoguePool(
            "我要去屏幕那边看看。", "路线已想好，从绕开这个图标开始。");

        internal readonly DialoguePool IconArrival = new DialoguePool(
            "这个角落看东西挺清楚。", "我在这里停一下，等会儿接着走。");

        internal readonly DialoguePool FocusStarted = new DialoguePool(
            "你做这一件事，我替你看表。", "计时开始，我先把提示灯调暗一点。");

        internal readonly DialoguePool FocusFinished = new DialoguePool(
            "这轮做完了，活动一下手腕吧。", "时间到了。你可以先站起来喝口水。");

        internal readonly DialoguePool BreakStarted = new DialoguePool(
            "趁休息看看远处，我在这里等你。", "休息计时开始，我也停一停。");

        internal readonly DialoguePool Notes = new DialoguePool(
            "今天的巡游记录：我经过了两个空角落。", "天线朝左的时候，我好像能听见风。",
            "我喜欢深色壁纸，电量灯在上面格外显眼。", "零件没少，螺丝也都在，今天状态不错。");
    }
}
