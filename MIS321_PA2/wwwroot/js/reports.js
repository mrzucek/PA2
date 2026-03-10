(() => {
    const filters = document.getElementById("reportFilters");
    if (!filters) return;

    filters.addEventListener("submit", (e) => {
        const from = filters.dateFrom?.value;
        const to = filters.dateTo?.value;
        if (from && to && from > to) {
            e.preventDefault();
            alert("Date From cannot be after Date To.");
        }
    });
})();
