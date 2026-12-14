(function () {
  "use strict";

  function getApiUrl(element, route) {
    var baseUrl = (element.getAttribute("data-api-base-url") || "").replace(/\/+$/, "");
    return baseUrl ? baseUrl + "/" + route : "/api/" + route;
  }

  var nl = document.getElementById("newsletter");
  if (nl) {
    nl.addEventListener("submit", async function (e) {
      e.preventDefault();
      var message = document.getElementById("nl-msg");
      var submit = nl.querySelector('button[type="submit"]');
      var email = nl.querySelector('input[name="email"]');
      message.textContent = "";
      submit.disabled = true;

      try {
        var response = await fetch(getApiUrl(nl, "subscribe"), {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ email: email.value })
        });

        if (!response.ok) {
          throw new Error("The subscription request could not be completed.");
        }

        message.textContent =
          "If this address can be subscribed, a confirmation email will arrive shortly. Please check your inbox.";
        nl.reset();
      } catch (error) {
        message.textContent =
          "We couldn't process your request right now. Please try again in a little while.";
      } finally {
        submit.disabled = false;
      }
    });
  }

  var confirmation = document.getElementById("newsletter-confirmation");
  if (confirmation) {
    var confirmationMessage = document.getElementById("confirmation-msg");
    var confirmationButton = document.getElementById("confirm-subscription");
    var token = new URLSearchParams(window.location.hash.slice(1)).get("token");

    if (!token) {
      confirmationMessage.textContent =
        "This confirmation link is missing its token. Please use the link from your confirmation email.";
      confirmationButton.disabled = true;
    } else {
      confirmation.addEventListener("submit", async function (e) {
        e.preventDefault();
        confirmationButton.disabled = true;
        confirmationMessage.textContent = "";

        try {
          var response = await fetch(getApiUrl(confirmation, "confirm"), {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ token: token })
          });
          var result = await response.json();

          if (!response.ok) {
            throw new Error(result.message || "This confirmation link is invalid or has expired.");
          }

          token = "";
          window.history.replaceState(null, "", window.location.pathname);
          confirmationMessage.textContent = result.message;
        } catch (error) {
          confirmationMessage.textContent =
            error.message || "We couldn't confirm your subscription. Please try again.";
          confirmationButton.disabled = false;
        }
      });
    }
  }

  var y = document.getElementById("year");
  if (y) y.textContent = new Date().getFullYear();
})();
