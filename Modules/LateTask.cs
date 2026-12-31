using System;
using System.Collections.Generic;
namespace TownOfHostZero
{
    class LateTask
    {
        public string name;
        public float timer;
        public Action action;
        public static List<LateTask> Tasks = new();
        public bool Run(float deltaTime)
        {
            timer -= deltaTime;
            if (timer <= 0)
            {
                action();
                return true;
            }
            return false;
        }
        public LateTask(Action action, float time, string name = "No Name Task")
        {
            this.action = action;
            this.timer = time;
            this.name = name;
            Tasks.Add(this);
            if (name != "")
                Logger.Info("\"" + name + "\" is created", "LateTask");
        }
        // 毎フレーム呼ばれるので、終わった分を消すための一時リストは使い回す
        private static readonly List<LateTask> TasksToRemove = new();
        public static void Update(float deltaTime)
        {
            if (Tasks.Count == 0) return;
            TasksToRemove.Clear();
            // この回の処理中に作られた LateTask は次のフレームから数える
            // (同じ回で動かすと、すぐ次の LateTask を作る処理が 1 フレームの中で何千回も繰り返されて固まる)
            int count = Tasks.Count;
            for (int i = 0; i < count; i++)
            {
                var task = Tasks[i];
                try
                {
                    if (task.Run(deltaTime))
                    {
                        if (task.name != "")
                            Logger.Info($"\"{task.name}\" is finished", "LateTask");
                        TasksToRemove.Add(task);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error($"{ex.GetType()}: {ex.Message}  in \"{task.name}\"\n{ex.StackTrace}", "LateTask.Error", false);
                    TasksToRemove.Add(task);
                }
            }
            if (TasksToRemove.Count == 0) return;
            foreach (var task in TasksToRemove) Tasks.Remove(task);
            TasksToRemove.Clear();
        }
    }
}