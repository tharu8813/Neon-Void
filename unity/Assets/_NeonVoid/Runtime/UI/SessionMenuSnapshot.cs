using System;
using System.Collections.Generic;
using System.Globalization;
using NeonVoid.Progression.Save;

namespace NeonVoid.UI
{
    /// <summary>Read-only menu summary; no disk IO, creation, replacement or run allocation.</summary>
    public readonly struct SessionMenuSnapshot
    {
        public readonly string SaveLabel, Identity, Growth, Clones, Plugins, Notice, EnterLabel;
        public readonly bool CanEnter;

        private SessionMenuSnapshot(string save, string identity, string growth, string clones,
            string plugins, string notice, string enter, bool canEnter)
        {
            SaveLabel=save; Identity=identity; Growth=growth; Clones=clones; Plugins=plugins;
            Notice=notice; EnterLabel=enter; CanEnter=canEnter;
        }

        public static SessionMenuSnapshot From(SaveDocument document, SaveCommitReadiness readiness,
            SlotBootstrapVerdict verdict, string slot, int? unsettledPurifiedRuns = null)
        {
            string label = readiness == SaveCommitReadiness.Sandbox ? "샌드박스 저장 · 실제 백신과 분리" :
                readiness == SaveCommitReadiness.Committing ? "실제 저장 연결" :
                readiness == SaveCommitReadiness.Halted ? "저장 중단" :
                readiness == SaveCommitReadiness.Unavailable ? "저장 연결 실패" : "저장 꺼짐";
            if (!string.IsNullOrEmpty(slot)) label += " · " + slot;
            bool ready = readiness == SaveCommitReadiness.Sandbox || readiness == SaveCommitReadiness.Committing;
            var vaccine = document?.vaccine;
            bool practice = readiness == SaveCommitReadiness.SwitchedOff && verdict == SlotBootstrapVerdict.NotConnected && vaccine == null;
            bool enter = (ready && vaccine != null && vaccine.alive) || practice;
            string notice = !enter ? "저장이 준비되지 않았습니다. 데이터를 덮어쓰지 않습니다." :
                practice ? "저장 없는 연습입니다. 영구 성장과 철수 정산이 기록되지 않습니다." :
                readiness == SaveCommitReadiness.Sandbox ? "연습용 복제와 성장만 저장됩니다. 실제 백신은 변경되지 않습니다." :
                "출전 플러그인은 사망 시 소실됩니다. 최종 파기 시 영구 성장과 DB도 소실됩니다.";
            if (vaccine != null && !vaccine.alive)
                notice = "최종 파기된 백신입니다. 이 메뉴는 새 백신을 생성하거나 복구하지 않습니다.";
            else if (ready && verdict == SlotBootstrapVerdict.StartedNextVaccine)
                notice += " 기존 자동 준비 정책으로 다음 세대가 생성되었습니다.";
            if (ready && vaccine != null && vaccine.alive)
            {
                int count = unsettledPurifiedRuns ?? CountUnsettledPurifiedRuns(document);
                if (count > 0)
                    notice += $"\n정화 기록은 있으나 철수·사망 정산 기록이 없는 의뢰: {count}개. " +
                        "이전 의뢰 재개·포기 정책은 미확정입니다. 이어하기는 허브 입장이며 이전 의뢰를 복원하지 않습니다.";
            }
            string identity = vaccine == null ? "저장된 백신 정보 없음" :
                vaccine.alive ? $"백신 · 세대 {vaccine.generation}" : $"최종 파기 · 세대 {vaccine.generation}";
            string growth = vaccine == null ? "영구 성장 —" :
                $"Lv.{vaccine.permanentLevel} · 누적 {vaccine.permanentXp} XP · 미사용 {vaccine.unusedStatPoints}p";
            string clones = vaccine == null ? "복제 —" : !vaccine.alive ? "복제 0 · 최종 파기" :
                $"복제 {vaccine.copiesRemaining} / {VaccineSaveState.DesignStartingCopies}" +
                (vaccine.copiesRemaining == 0 ? " · 마지막 기회" : "");
            string plugins = vaccine == null ? "플러그인 —" :
                $"보관 DB {vaccine.archivePluginInstanceIds?.Count ?? 0} · 출전 {vaccine.carriedPluginInstanceIds?.Count ?? 0}";
            string action = practice ? "연습 허브 입장" : !enter ? "입장 불가" :
                verdict == SlotBootstrapVerdict.CreatedSlot || verdict == SlotBootstrapVerdict.StartedNextVaccine
                    ? "새 백신으로 허브 입장" : "이어하기 · 허브 입장";
            return new SessionMenuSnapshot(label,identity,growth,clones,plugins,notice,action,enter);
        }

        /// <summary>
        /// Read-only evidence, NOT a reconstructed run or a crash detector (D-001/D-017).
        /// A run allocation alone proves no gameplay, since bootstrap also allocates one.
        /// Only committed purification receipts without committed extraction/death count.
        /// Historical generations retain receipts for dedupe but are excluded from this notice.
        /// </summary>
        public static int CountUnsettledPurifiedRuns(SaveDocument document)
        {
            if (document?.vaccine == null || !document.vaccine.alive || document.receipts == null)
                return 0;
            int generationStart = 0;
            foreach (var receipt in document.receipts)
                if (receipt != null && receipt.command == "StartNextVaccine")
                    generationStart = Math.Max(generationStart, receipt.revisionApplied);

            var purified = new HashSet<long>();
            var settled = new HashSet<long>();
            foreach (var receipt in document.receipts)
            {
                if (receipt == null || receipt.revisionApplied <= generationStart ||
                    string.IsNullOrEmpty(receipt.receiptId)) continue;
                string id = receipt.receiptId;
                long run;
                switch (receipt.command)
                {
                    case "CleanseHardware":
                        if (!id.StartsWith("cleanse:", StringComparison.Ordinal)) break;
                        int end = id.IndexOf(':', 8);
                        if (end > 8 && end < id.Length - 1 &&
                            TryRun(id.Substring(8, end - 8), document.runsStarted, out run))
                            purified.Add(run);
                        break;
                    case "ExtractRun":
                        if (id.StartsWith("extract:", StringComparison.Ordinal) &&
                            TryRun(id.Substring(8), document.runsStarted, out run))
                            settled.Add(run);
                        break;
                    case "RegisterDeath":
                        if (TryDeathRun(id, document.runsStarted, out run))
                            settled.Add(run);
                        break;
                }
            }
            purified.ExceptWith(settled);
            return purified.Count;
        }

        private static bool TryRun(string text, int maxRun, out long run) =>
            long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out run) &&
            run > 0 && run <= maxRun;

        private static bool TryDeathRun(string id, int maxRun, out long run)
        {
            run = 0;
            const string prefix = "death:run";
            if (!id.StartsWith(prefix, StringComparison.Ordinal)) return false;
            int actor = id.IndexOf("-actor", prefix.Length, StringComparison.Ordinal);
            if (actor <= prefix.Length) return false;
            int death = id.IndexOf("-death", actor + 6, StringComparison.Ordinal);
            if (death <= actor + 6) return false;
            return TryRun(id.Substring(prefix.Length, actor - prefix.Length), maxRun, out run) &&
                int.TryParse(id.Substring(actor + 6, death - actor - 6), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int actorId) && actorId > 0 &&
                int.TryParse(id.Substring(death + 6), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int sequence) && sequence > 0;
        }
    }
}
