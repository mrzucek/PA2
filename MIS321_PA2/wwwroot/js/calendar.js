(() => {
    const calendarEl = document.getElementById("calendar");
    if (!calendarEl || !Array.isArray(window.calendarEvents)) return;

    const now = new Date();
    const year = now.getFullYear();
    const month = now.getMonth();
    const firstDay = new Date(year, month, 1);
    const daysInMonth = new Date(year, month + 1, 0).getDate();
    const startOffset = firstDay.getDay();

    for (let i = 0; i < startOffset; i++) {
        const empty = document.createElement("div");
        empty.className = "calendar-day bg-light";
        calendarEl.appendChild(empty);
    }

    const grouped = {};
    window.calendarEvents.forEach((event) => {
        grouped[event.date] = grouped[event.date] || [];
        grouped[event.date].push(event);
    });

    for (let day = 1; day <= daysInMonth; day++) {
        const dateObj = new Date(year, month, day);
        const dateStr = dateObj.toISOString().slice(0, 10);
        const box = document.createElement("div");
        box.className = "calendar-day";
        box.innerHTML = `<div class="date-label">${dateStr}</div>`;

        (grouped[dateStr] || []).forEach((event) => {
            const item = document.createElement("div");
            item.className = "calendar-event";
            item.textContent = `${event.startTime} ${event.title} (${event.trainerName})`;
            box.appendChild(item);
        });
        calendarEl.appendChild(box);
    }
})();
