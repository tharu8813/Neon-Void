using NeonVoid.Progression.Save;

namespace NeonVoid.UI
{
    /// <summary>What one save-file card on the title screen says. Pure, so it is tested without a scene.</summary>
    public readonly struct SaveSlotCard
    {
        public readonly string Header, Title, Line1, Line2, Line3, Action;
        public readonly bool CanStart;
        public readonly SaveSlotPeekState State;

        private SaveSlotCard(string header, string title, string line1, string line2, string line3,
            string action, bool canStart, SaveSlotPeekState state)
        {
            Header = header; Title = title; Line1 = line1; Line2 = line2; Line3 = line3;
            Action = action; CanStart = canStart; State = state;
        }

        public static SaveSlotCard From(in SaveSlotPeek peek)
        {
            int number = SaveSlotCatalog.NumberOf(peek.SlotId);
            string header = number > 0 ? $"FILE {number}" : peek.SlotId;
            VaccineSaveState vaccine = peek.Document?.vaccine;

            switch (peek.State)
            {
                case SaveSlotPeekState.Empty:
                    return new SaveSlotCard(header, "빈 슬롯", "저장된 백신이 없습니다.",
                        "선택하면 새 백신이 생성됩니다.", string.Empty, "새 게임", true, peek.State);

                case SaveSlotPeekState.Unreadable:
                    return new SaveSlotCard(header, "읽을 수 없음", "이 파일을 열 수 없습니다.",
                        "데이터를 덮어쓰거나 삭제하지 않습니다.", peek.Detail, "시작 불가", false, peek.State);
            }

            string title = vaccine == null ? "백신 정보 없음"
                : vaccine.alive ? $"백신 · 세대 {vaccine.generation}"
                : $"최종 파기 · 세대 {vaccine.generation}";
            string growth = vaccine == null ? "—"
                : $"Lv.{vaccine.permanentLevel} · 미사용 {vaccine.unusedStatPoints}p";
            string clones = vaccine == null ? "—"
                : !vaccine.alive ? "복제 0 · 최종 파기"
                : $"복제 {vaccine.copiesRemaining} / {VaccineSaveState.DesignStartingCopies}" +
                  (vaccine.copiesRemaining == 0 ? " · 마지막 기회" : string.Empty);
            int runs = peek.Document != null ? peek.Document.runsStarted : 0;
            string record = $"의뢰 {runs}회 · DB {vaccine?.archivePluginInstanceIds?.Count ?? 0}개";

            if (peek.State == SaveSlotPeekState.Destroyed)
            {
                // The title does not create the successor itself: opening the slot hands it to
                // VaccineSlotBootstrap, whose existing autoStartNextVaccine policy decides. This
                // card only says what that policy does with the loop scene's shipped setting.
                return new SaveSlotCard(header, title, "영구 성장과 DB는 소실되었습니다.", clones, record,
                    "다음 세대로 시작", true, peek.State);
            }

            string action = peek.State == SaveSlotPeekState.NeedsRecovery ? "백업 복구 후 이어하기" : "이어하기";
            return new SaveSlotCard(header, title, growth, clones, record, action, true, peek.State);
        }
    }
}
