window.cgnSearch = {
    // Abre o cierra el dropdown
    toggleDropdown: function (id) {
        const dropdown = document.getElementById(id);
        if (dropdown) {
            dropdown.style.display = dropdown.style.display === 'block' ? 'none' : 'block';
        }
    },
    // Cierra el dropdown
    closeDropdown: function (id) {
        const dropdown = document.getElementById(id);
        if (dropdown) {
            dropdown.style.display = 'none';
        }
    },
    // Cierra al hacer clic fuera
    setupClickOutside: function (inputId, dropdownId) {
        document.addEventListener('click', function (e) {
            const input = document.getElementById(inputId);
            const dropdown = document.getElementById(dropdownId);
            if (input && dropdown && !input.contains(e.target) && !dropdown.contains(e.target)) {
                dropdown.style.display = 'none';
            }
        });
    }
};