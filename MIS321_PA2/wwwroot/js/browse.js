(() => {
    const filterForm = document.getElementById("browseFilters");
    if (!filterForm) return;

    filterForm.addEventListener("submit", (e) => {
        const min = Number(filterForm.minPrice?.value || 0);
        const max = Number(filterForm.maxPrice?.value || 0);
        if (min && max && min > max) {
            e.preventDefault();
            alert("Min price cannot be greater than max price.");
        }
    });
})();
