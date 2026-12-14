(function () {
  "use strict";

  // ---- Newsletter (not connected yet) --------------------------------------
  // Connect a provider such as Buttondown, Mailchimp or Kit, then replace this
  // handler with their form action. Until then, nothing is stored.
  var nl = document.getElementById("newsletter");
  if (nl) {
    nl.addEventListener("submit", function (e) {
      e.preventDefault();
      document.getElementById("nl-msg").textContent =
        "The newsletter is launching soon. Follow Hajra on LinkedIn in the meantime!";
    });
  }

  var y = document.getElementById("year");
  if (y) y.textContent = new Date().getFullYear();
})();
