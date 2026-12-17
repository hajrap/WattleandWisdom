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

  var brevoForm = document.getElementById("sib-form");
  if (brevoForm) {
    brevoForm.addEventListener("submit", async function (e) {
      e.preventDefault();
      var submit = brevoForm.querySelector('button[type="submit"]');
      var successMessage = document.getElementById("sib-success");
      var errorMessage = document.getElementById("sib-error");
      successMessage.hidden = true;
      errorMessage.hidden = true;
      submit.disabled = true;

      try {
        var url = new URL(brevoForm.action);
        url.searchParams.set("isAjax", "1");
        var response = await fetch(url.toString(), {
          method: "POST",
          body: new FormData(brevoForm)
        });
        var result = await response.json();

        if (!response.ok || !result.success) {
          throw new Error("Brevo did not accept the subscription.");
        }

        brevoForm.reset();
        successMessage.hidden = false;
      } catch (error) {
        errorMessage.hidden = false;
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

  var articleToggle = document.getElementById("toggle-articles");
  var additionalArticles = document.getElementById("additional-articles");
  if (articleToggle && additionalArticles) {
    articleToggle.addEventListener("click", function () {
      var expanded = articleToggle.getAttribute("aria-expanded") === "true";
      articleToggle.setAttribute("aria-expanded", String(!expanded));
      additionalArticles.hidden = expanded;
      articleToggle.textContent = expanded ? "All articles →" : "Show fewer articles ↑";
    });
  }

  var articleBody = document.querySelector("article.article-body");
  if (articleBody) {
    var articleId = window.location.pathname.replace(/^\//, "").replace(/\.html$/, "");
    var visitorId;
    var likes = document.createElement("div");
    likes.className = "article-likes";
    likes.setAttribute("role", "group");
    likes.setAttribute("aria-label", "Article likes");

    var likeButton = document.createElement("button");
    likeButton.className = "article-like-button";
    likeButton.type = "button";
    likeButton.disabled = true;
    likeButton.setAttribute("aria-pressed", "false");
    likeButton.setAttribute("aria-label", "Like this article");

    var heart = document.createElement("span");
    heart.className = "article-like-heart";
    heart.setAttribute("aria-hidden", "true");
    heart.textContent = "♥";

    var likeLabel = document.createElement("span");
    likeLabel.textContent = "Like";

    var count = document.createElement("span");
    count.className = "article-like-count";
    count.textContent = "Loading likes…";

    likeButton.append(heart, likeLabel);

    var note = document.createElement("span");
    note.className = "article-like-note";
    note.textContent = "One like per browser profile.";

    var status = document.createElement("span");
    status.className = "article-like-status";
    status.setAttribute("role", "status");
    status.setAttribute("aria-live", "polite");
    status.textContent = "Loading likes…";

    likes.append(likeButton, count, note, status);
    articleBody.insertAdjacentElement("afterend", likes);

    function getVisitorId() {
      var storageKey = "wattleandwisdom-anonymous-like-id";
      var storedId = window.localStorage.getItem(storageKey);
      if (storedId && /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i.test(storedId)) {
        return storedId;
      }

      if (!window.crypto || !window.crypto.getRandomValues) {
        throw new Error("Secure browser storage is unavailable.");
      }

      var bytes = new Uint8Array(16);
      window.crypto.getRandomValues(bytes);
      bytes[6] = (bytes[6] & 15) | 64;
      bytes[8] = (bytes[8] & 63) | 128;
      var hex = Array.from(bytes, function (byte) {
        return byte.toString(16).padStart(2, "0");
      }).join("");
      storedId = [
        hex.slice(0, 8),
        hex.slice(8, 12),
        hex.slice(12, 16),
        hex.slice(16, 20),
        hex.slice(20)
      ].join("-");
      window.localStorage.setItem(storageKey, storedId);
      return storedId;
    }

    async function sendLikeRequest(liked) {
      var response = await fetch(getApiUrl(articleBody, "article-likes"), {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          articleId: articleId,
          visitorId: visitorId,
          liked: liked
        })
      });

      if (!response.ok) {
        throw new Error("The likes service could not complete the request.");
      }

      var result = await response.json();
      if (!Number.isInteger(result.count) || result.count < 0 || typeof result.liked !== "boolean") {
        throw new Error("The likes service returned an invalid response.");
      }

      return result;
    }

    function showLikeState(state) {
      likeButton.setAttribute("aria-pressed", String(state.liked));
      likeButton.setAttribute("aria-label", state.liked ? "Unlike this article" : "Like this article");
      likeLabel.textContent = state.liked ? "Liked" : "Like";
      count.textContent = state.count + (state.count === 1 ? " like" : " likes");
    }

    try {
      visitorId = getVisitorId();
      sendLikeRequest(null).then(function (state) {
        showLikeState(state);
        status.textContent = "";
        likeButton.disabled = false;
      }).catch(function () {
        count.textContent = "Unavailable";
        likeButton.disabled = false;
        status.textContent = "Likes could not be loaded. Try again by liking this article.";
      });

      likeButton.addEventListener("click", async function () {
        var nextLiked = likeButton.getAttribute("aria-pressed") !== "true";
        likeButton.disabled = true;
        status.textContent = "Saving your response…";

        try {
          var state = await sendLikeRequest(nextLiked);
          showLikeState(state);
          status.textContent = nextLiked ? "Thanks for liking this article." : "Your like was removed.";
          if (state.liked) {
            likeButton.classList.remove("is-animating");
            void heart.offsetWidth;
            likeButton.classList.add("is-animating");
          }
        } catch (error) {
          status.textContent = "Your like could not be saved. Please try again.";
        } finally {
          likeButton.disabled = false;
        }
      });
    } catch (error) {
      likeButton.disabled = true;
      status.textContent = "Likes are unavailable because browser storage could not be accessed.";
    }
  }
})();
