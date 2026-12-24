(function () {
  "use strict";

  function initPicker(root) {
    if (!root || root.dataset.pickerBound === "1") return;
    root.dataset.pickerBound = "1";

    const maxPicks = parseInt(root.dataset.maxPicks || "10", 10);
    const athletesJsonEl = root.querySelector("[data-athletes-json]");
    if (!athletesJsonEl) return;

    let athletes = [];
    try {
      athletes = JSON.parse(athletesJsonEl.textContent || "[]");
    } catch (_) {
      athletes = [];
    }

    const athleteMap = new Map();
    athletes.forEach((a) => athleteMap.set(a.id, a));

    const hiddenInput = root.querySelector('input[name="competitorIds"]');
    const slotsContainer = root.querySelector("[data-slots-container]");
    const rosterContainer = root.querySelector("[data-roster-list]");
    const searchInput = root.querySelector("[data-athlete-search]");
    const nationButtons = root.querySelectorAll("[data-nation-filter]");
    const countLabel = root.querySelector("[data-filled-count]");
    const clearBtn = root.querySelector("[data-clear-picks]");
    const submitBtn = root.querySelector("[data-submit-picks]");

    // slots[0..maxPicks-1] holds competitorId (number) or null
    const initialIds = (hiddenInput.value || "")
      .split(",")
      .map((s) => parseInt(s.trim(), 10))
      .filter((n) => !Number.isNaN(n) && athleteMap.has(n));

    const slots = new Array(maxPicks).fill(null);
    for (let i = 0; i < Math.min(maxPicks, initialIds.length); i++) {
      slots[i] = initialIds[i];
    }

    let activeSlotIndex = slots.findIndex((s) => s === null);
    if (activeSlotIndex === -1) activeSlotIndex = 0;

    let activeNation = "ALL";
    let dragSourceIndex = null;

    function syncHiddenInput() {
      const compact = slots.filter((id) => id !== null);
      hiddenInput.value = compact.join(",");
      const filled = compact.length;
      if (countLabel) {
        countLabel.textContent = filled + " / " + maxPicks;
      }
      if (submitBtn) {
        const ready = filled === maxPicks;
        submitBtn.disabled = !ready;
        submitBtn.classList.toggle("opacity-50", !ready);
        submitBtn.classList.toggle("cursor-not-allowed", !ready);
      }
    }

    function escapeHtml(str) {
      return String(str)
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;");
    }

    function slotPtsHint(pos, mult) {
      if (maxPicks === 1) return "10→1 pkt";
      if (pos === 1) return 10 * mult + " pkt za dokładne miejsce";
      if (pos === 2) return 8 * mult + " pkt za dokładne miejsce";
      if (pos === 3) return 7 * mult + " pkt za dokładne miejsce";
      if (pos <= 6) return 5 * mult + " pkt za dokładne miejsce";
      return 3 * mult + " pkt za dokładne miejsce";
    }

    const multiplier = parseInt(root.dataset.multiplier || "1", 10);

    function renderSlots() {
      if (!slotsContainer) return;
      let html = "";

      for (let i = 0; i < maxPicks; i++) {
        const pos = i + 1;
        if (maxPicks === 10 && (pos === 1 || pos === 4 || pos === 7)) {
          const headerText =
            pos === 1
              ? `Podium 1–3 · +${6 * multiplier}, jeśli wszystkie 3 są na podium · ${10 * multiplier}/${8 * multiplier}/${7 * multiplier} za dokładne miejsce`
              : pos === 4
              ? `Miejsca 4–6 · +${4 * multiplier}, jeśli wszystkie 3 mieszczą się w 4–6 · ${5 * multiplier} za dokładne miejsce`
              : `Miejsca 7–10 · +${1 * multiplier}, jeśli wszystkie 4 mieszczą się w 7–10 · ${3 * multiplier} za dokładne miejsce`;
          html += `<div class="slot-group-label">${escapeHtml(headerText)}</div>`;
        }

        const compId = slots[i];
        const athlete = compId !== null ? athleteMap.get(compId) : null;
        const isActive = i === activeSlotIndex;
        const posClass =
          pos === 1
            ? "slot-badge-gold"
            : pos === 2
            ? "slot-badge-silver"
            : pos === 3
            ? "slot-badge-bronze"
            : "slot-badge-default";

        if (athlete) {
          html += `
            <div class="picker-slot picker-slot-filled ${isActive ? "picker-slot-active" : ""}"
                 draggable="true"
                 data-slot-index="${i}">
              <div class="flex items-center gap-2.5 min-w-0">
                <span class="slot-badge ${posClass}">${pos}</span>
                <span class="nation-tag">${escapeHtml(athlete.nation)}</span>
                <span class="font-semibold text-slate-900 truncate text-sm">${escapeHtml(athlete.name)}</span>
              </div>
              <div class="flex items-center gap-1 shrink-0">
                ${
                  maxPicks > 1
                    ? `<button type="button" class="slot-icon-btn" data-move-up="${i}" title="Przesuń w górę" ${i === 0 ? "disabled" : ""}>↑</button>
                       <button type="button" class="slot-icon-btn" data-move-down="${i}" title="Przesuń w dół" ${i === maxPicks - 1 ? "disabled" : ""}>↓</button>`
                    : ""
                }
                <button type="button" class="slot-icon-btn slot-remove-btn" data-remove-slot="${i}" title="Usuń">✕</button>
              </div>
            </div>`;
        } else {
          html += `
            <div class="picker-slot picker-slot-empty ${isActive ? "picker-slot-active" : ""}"
                 data-slot-index="${i}">
              <div class="flex items-center gap-2.5">
                <span class="slot-badge ${posClass}">${pos}</span>
                <span class="text-sm text-slate-400">${isActive ? "Wybierz skoczka z listy →" : "Puste miejsce — dotknij, aby wybrać"}</span>
              </div>
              <span class="font-mono text-xs text-slate-400">${escapeHtml(slotPtsHint(pos, multiplier))}</span>
            </div>`;
        }
      }

      slotsContainer.innerHTML = html;
      syncHiddenInput();
    }

    function renderRoster() {
      if (!rosterContainer) return;
      const q = (searchInput ? searchInput.value : "").trim().toLowerCase();
      const pickedIndexById = new Map();
      slots.forEach((id, idx) => {
        if (id !== null) pickedIndexById.set(id, idx + 1);
      });

      const filtered = athletes.filter((a) => {
        if (activeNation !== "ALL" && a.nation !== activeNation) return false;
        if (!q) return true;
        return (
          a.name.toLowerCase().includes(q) ||
          a.nation.toLowerCase().includes(q)
        );
      });

      if (filtered.length === 0) {
        rosterContainer.innerHTML = `<div class="p-6 text-center text-sm text-slate-500">Brak skoczków pasujących do filtrów.</div>`;
        return;
      }

      let html = "";
      for (const a of filtered) {
        const pickedPos = pickedIndexById.get(a.id);
        const wcText = a.wcRank ? `PŚ #${a.wcRank} · ${a.wcPts} pkt` : "Skład PŚ";
        if (pickedPos) {
          html += `
            <button type="button"
                    class="roster-row roster-row-picked"
                    data-pick-athlete="${a.id}">
              <div class="flex items-center gap-2.5 min-w-0">
                <span class="nation-tag">${escapeHtml(a.nation)}</span>
                <span class="font-medium text-slate-500 truncate text-sm">${escapeHtml(a.name)}</span>
              </div>
              <span class="picked-pill">Wybrano #${pickedPos}</span>
            </button>`;
        } else {
          html += `
            <button type="button"
                    class="roster-row"
                    data-pick-athlete="${a.id}">
              <div class="flex items-center gap-2.5 min-w-0">
                <span class="nation-tag">${escapeHtml(a.nation)}</span>
                <span class="font-semibold text-slate-800 truncate text-sm">${escapeHtml(a.name)}</span>
              </div>
              <span class="font-mono text-xs text-slate-500 shrink-0">${escapeHtml(wcText)}</span>
            </button>`;
        }
      }

      rosterContainer.innerHTML = html;
    }

    function pickAthlete(compId) {
      const existingIdx = slots.indexOf(compId);
      if (existingIdx !== -1) {
        // Clicking an already-picked jumper toggles/removes them
        slots[existingIdx] = null;
        activeSlotIndex = existingIdx;
        renderSlots();
        renderRoster();
        return;
      }

      let targetIdx = activeSlotIndex;
      if (targetIdx < 0 || targetIdx >= maxPicks) {
        targetIdx = slots.findIndex((s) => s === null);
      }
      if (targetIdx === -1) targetIdx = maxPicks - 1;

      slots[targetIdx] = compId;

      const nextEmpty = slots.findIndex((s, idx) => idx > targetIdx && s === null);
      if (nextEmpty !== -1) {
        activeSlotIndex = nextEmpty;
      } else {
        const anyEmpty = slots.findIndex((s) => s === null);
        activeSlotIndex = anyEmpty !== -1 ? anyEmpty : Math.min(maxPicks - 1, targetIdx + 1);
      }

      renderSlots();
      renderRoster();
    }

    slotsContainer.addEventListener("click", (e) => {
      const upBtn = e.target.closest("[data-move-up]");
      if (upBtn) {
        e.stopPropagation();
        const idx = parseInt(upBtn.dataset.moveUp, 10);
        if (idx > 0) {
          const tmp = slots[idx - 1];
          slots[idx - 1] = slots[idx];
          slots[idx] = tmp;
          activeSlotIndex = idx - 1;
          renderSlots();
          renderRoster();
        }
        return;
      }

      const downBtn = e.target.closest("[data-move-down]");
      if (downBtn) {
        e.stopPropagation();
        const idx = parseInt(downBtn.dataset.moveDown, 10);
        if (idx < maxPicks - 1) {
          const tmp = slots[idx + 1];
          slots[idx + 1] = slots[idx];
          slots[idx] = tmp;
          activeSlotIndex = idx + 1;
          renderSlots();
          renderRoster();
        }
        return;
      }

      const rmBtn = e.target.closest("[data-remove-slot]");
      if (rmBtn) {
        e.stopPropagation();
        const idx = parseInt(rmBtn.dataset.removeSlot, 10);
        slots[idx] = null;
        activeSlotIndex = idx;
        renderSlots();
        renderRoster();
        return;
      }

      const slotEl = e.target.closest("[data-slot-index]");
      if (slotEl) {
        activeSlotIndex = parseInt(slotEl.dataset.slotIndex, 10);
        renderSlots();
      }
    });

    slotsContainer.addEventListener("dragstart", (e) => {
      const slotEl = e.target.closest("[data-slot-index]");
      if (!slotEl) return;
      dragSourceIndex = parseInt(slotEl.dataset.slotIndex, 10);
      e.dataTransfer.effectAllowed = "move";
    });

    slotsContainer.addEventListener("dragover", (e) => {
      const slotEl = e.target.closest("[data-slot-index]");
      if (!slotEl || dragSourceIndex === null) return;
      e.preventDefault();
      e.dataTransfer.dropEffect = "move";
    });

    slotsContainer.addEventListener("drop", (e) => {
      const slotEl = e.target.closest("[data-slot-index]");
      if (!slotEl || dragSourceIndex === null) return;
      e.preventDefault();
      const targetIdx = parseInt(slotEl.dataset.slotIndex, 10);
      if (targetIdx !== dragSourceIndex) {
        const tmp = slots[targetIdx];
        slots[targetIdx] = slots[dragSourceIndex];
        slots[dragSourceIndex] = tmp;
        activeSlotIndex = targetIdx;
        renderSlots();
        renderRoster();
      }
      dragSourceIndex = null;
    });

    rosterContainer.addEventListener("click", (e) => {
      const btn = e.target.closest("[data-pick-athlete]");
      if (!btn) return;
      const compId = parseInt(btn.dataset.pickAthlete, 10);
      if (!Number.isNaN(compId)) {
        pickAthlete(compId);
      }
    });

    if (searchInput) {
      searchInput.addEventListener("input", () => renderRoster());
    }

    nationButtons.forEach((btn) => {
      btn.addEventListener("click", () => {
        activeNation = btn.dataset.nationFilter || "ALL";
        nationButtons.forEach((b) => b.classList.toggle("nation-chip-active", b === btn));
        renderRoster();
      });
    });

    if (clearBtn) {
      clearBtn.addEventListener("click", () => {
        for (let i = 0; i < maxPicks; i++) slots[i] = null;
        activeSlotIndex = 0;
        renderSlots();
        renderRoster();
      });
    }

    renderSlots();
    renderRoster();
  }

  function scanAllPickers(scope) {
    const roots = (scope || document).querySelectorAll("[data-typer-picker]");
    roots.forEach(initPicker);
  }

  document.addEventListener("DOMContentLoaded", () => scanAllPickers(document));
  document.body?.addEventListener("htmx:afterSwap", (e) => scanAllPickers(e.target));
  window.addEventListener("load", () => {
    scanAllPickers(document);
    document.body?.addEventListener("htmx:afterSwap", (e) => scanAllPickers(e.target));
  });
})();
