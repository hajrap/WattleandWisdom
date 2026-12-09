(function () {
  "use strict";

  // ---- Ask Hajra ----------------------------------------------------------
  // Today: answers come from the DEMO_ANSWERS below.
  // Later: add an Azure Function at /api/ask (Azure OpenAI + Azure AI Search).
  // Once it exists, set USE_API to true and the widget will call it,
  // falling back to the demo answers if the API is unavailable.
  var USE_API = false;
  var API_URL = "/api/ask";

  var DEMO_ANSWERS = {
    "how do i handle retries in logic apps?":
      "Logic Apps lets you set a retry policy on each action (default, fixed or exponential interval), and 'run after' settings let you catch failures and handle them in a scope.\n\n[Demo answer: the live assistant will answer from Hajra's article and link to it.]",
    "where should i start with azure ai?":
      "A good first project is a simple Q&A over your own documents: Azure OpenAI to write answers and Azure AI Search to find the right content (a 'RAG' pattern).\n\n[Demo answer: the live assistant will link Hajra's beginner posts.]",
    "is hajra available to speak?":
      "Yes! Hajra speaks on cloud integration, AI and women in tech. Use the 'Invite me to speak' button below and include your event date, audience and topic."
  };
  var FALLBACK =
    "Good question! Once the live assistant is switched on, I'll search Hajra's articles and answer with links to the right posts. [Demo answer]";

  var log = document.getElementById("ask-log");
  var form = document.getElementById("ask-form");
  var input = document.getElementById("ask-input");
  var chips = document.getElementById("ask-chips");
  var busy = false;

  function addMsg(text, who) {
    var div = document.createElement("div");
    div.className = "msg " + (who === "me" ? "msg-me" : "msg-bot");
    div.textContent = text; // textContent: never render user input as HTML
    log.appendChild(div);
    log.scrollTop = log.scrollHeight;
    return div;
  }

  function demoAnswer(q) {
    return DEMO_ANSWERS[q.trim().toLowerCase()] || FALLBACK;
  }

  function getAnswer(q) {
    if (!USE_API) return Promise.resolve(demoAnswer(q));
    return fetch(API_URL, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ question: q })
    })
      .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); })
      .then(function (d) { return d.answer || demoAnswer(q); })
      .catch(function () { return demoAnswer(q); });
  }

  function ask(q) {
    q = (q || "").trim();
    if (!q || busy) return;
    busy = true;
    addMsg(q, "me");
    var typing = addMsg("Thinking…", "bot");
    typing.classList.add("msg-typing");
    getAnswer(q).then(function (a) {
      setTimeout(function () {
        typing.classList.remove("msg-typing");
        typing.textContent = a;
        log.scrollTop = log.scrollHeight;
        busy = false;
      }, USE_API ? 0 : 500);
    });
  }

  if (form) {
    form.addEventListener("submit", function (e) {
      e.preventDefault();
      if (busy) return; // keep the typed question until the current answer arrives
      ask(input.value);
      input.value = "";
    });
  }
  if (chips) {
    chips.addEventListener("click", function (e) {
      var b = e.target.closest(".chip");
      if (b) ask(b.textContent);
    });
  }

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
