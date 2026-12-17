// Store portal helpers: serial scanning, confirmations and the transfer lines table.
(function () {
    "use strict";

    function serialsIn(text) {
        var seen = {};
        return (text || "").split(/[\r\n,;\t ]+/).map(function (s) { return s.trim(); })
            .filter(function (s) {
                if (!s) { return false; }
                var key = s.toUpperCase();
                if (seen[key]) { return false; }
                seen[key] = true;
                return true;
            });
    }

    // Ask before a button that ships or receives stock.
    document.addEventListener("click", function (e) {
        var button = e.target.closest("[data-confirm]");
        if (button && !window.confirm(button.getAttribute("data-confirm"))) {
            e.preventDefault();
        }
    });

    // Ship: count the scanned serial numbers against the quantity to ship.
    document.querySelectorAll("textarea[data-serial-count]").forEach(function (box) {
        var needed = parseInt(box.getAttribute("data-serial-count"), 10);
        var status = document.querySelector('.scan-status[data-for="' + box.id + '"]');
        function update() {
            var count = serialsIn(box.value).length;
            if (!status) { return; }
            status.textContent = count + " of " + needed + " scanned";
            status.className = "scan-status " + (count === needed ? "ok" : "bad");
        }
        box.addEventListener("input", update);
        update();
    });

    // Receive: a scan ticks the matching serial number, so a store can check the box contents one by one.
    var find = document.querySelector(".scan-find");
    if (find) {
        var status = document.getElementById("scan-receive-status");
        find.addEventListener("keydown", function (e) {
            if (e.key !== "Enter") { return; }
            e.preventDefault();
            var value = find.value.trim().toUpperCase();
            find.value = "";
            if (!value) { return; }
            var match = Array.prototype.find.call(document.querySelectorAll("input[data-serial]"), function (c) {
                return c.getAttribute("data-serial").toUpperCase() === value;
            });
            if (match) {
                match.checked = true;
                var label = match.closest("label");
                label.classList.add("flash");
                label.scrollIntoView({ block: "nearest" });
                status.textContent = value + " ticked.";
                status.className = "scan-status ok";
            } else {
                status.textContent = value + " is not in transit on this transfer.";
                status.className = "scan-status bad";
            }
        });
    }

    // New transfer: add and remove rows, and renumber them so the server reads every row.
    var lines = document.getElementById("lines");
    if (lines) {
        var body = lines.querySelector("tbody");
        function renumber() {
            body.querySelectorAll("tr.line-row").forEach(function (row, i) {
                row.querySelectorAll("[name]").forEach(function (input) {
                    input.name = input.name.replace(/Lines\[\d+\]/, "Lines[" + i + "]");
                });
            });
        }
        document.getElementById("add-line").addEventListener("click", function () {
            var template = body.querySelector("tr.line-row");
            var row = template.cloneNode(true);
            row.querySelectorAll("input, textarea").forEach(function (input) { input.value = ""; });
            body.appendChild(row);
            renumber();
            row.querySelector("input").focus();
        });
        body.addEventListener("click", function (e) {
            if (!e.target.classList.contains("remove-line")) { return; }
            var rows = body.querySelectorAll("tr.line-row");
            var row = e.target.closest("tr");
            if (rows.length > 1) {
                row.remove();
            } else {
                row.querySelectorAll("input, textarea").forEach(function (input) { input.value = ""; });
            }
            renumber();
        });
        // Serial items: the quantity follows the number of scanned serials.
        body.addEventListener("input", function (e) {
            if (e.target.tagName !== "TEXTAREA") { return; }
            var qty = e.target.closest("tr").querySelector("input.qty");
            var count = serialsIn(e.target.value).length;
            if (count > 0) { qty.value = count; }
        });
        document.getElementById("create-form").addEventListener("submit", renumber);
    }

    // Filter the rows of a table as you type.
    document.querySelectorAll(".table-filter").forEach(function (input) {
        var table = document.getElementById(input.getAttribute("data-table"));
        input.addEventListener("input", function () {
            var q = input.value.trim().toUpperCase();
            table.querySelectorAll("tbody tr").forEach(function (row) {
                row.style.display = !q || row.textContent.toUpperCase().indexOf(q) >= 0 ? "" : "none";
            });
        });
    });
})();
