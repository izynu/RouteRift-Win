/* RouteFit site: mobile nav, active link, scroll reveal. No dependencies. */
(function () {
  "use strict";
  var toggle = document.querySelector(".nav-toggle");
  var links = document.querySelector(".nav-links");
  if (toggle && links) {
    toggle.addEventListener("click", function () {
      var open = links.classList.toggle("open");
      toggle.setAttribute("aria-expanded", open ? "true" : "false");
    });
    links.addEventListener("click", function (e) {
      if (e.target.tagName === "A") links.classList.remove("open");
    });
  }
  var here = location.pathname.replace(/\/index\.html$/, "/").replace(/\/$/, "/index.html");
  document.querySelectorAll(".nav-links a").forEach(function (a) {
    var p = new URL(a.getAttribute("href") || "", location.href).pathname;
    if (p.replace(/\/$/, "/index.html") === here || (p.endsWith("/") && here.endsWith("/index.html") && p === here.replace("index.html", ""))) {
      a.setAttribute("aria-current", "page");
    }
  });
  var els = document.querySelectorAll(".reveal");
  if ("IntersectionObserver" in window && els.length) {
    var io = new IntersectionObserver(function (entries) {
      entries.forEach(function (en) {
        if (en.isIntersecting) { en.target.classList.add("visible"); io.unobserve(en.target); }
      });
    }, { threshold: 0.12 });
    els.forEach(function (el) { io.observe(el); });
  } else {
    els.forEach(function (el) { el.classList.add("visible"); });
  }
})();
