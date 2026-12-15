// Idioma de la web de πDF (español / inglés).
//
// Cada texto del HTML lleva sus dos versiones en atributos, junto al propio
// elemento:
//   data-es / data-en                  → texto (textContent)
//   data-es-html / data-en-html        → texto con etiquetas (innerHTML)
//   data-es-ph / data-en-ph            → placeholder
//   data-es-title / data-en-title      → title
//   data-es-content / data-en-content  → content (meta description, og…)
//   data-es-aria / data-en-aria        → aria-label
//
// El idioma inicial sale del navegador (español si navigator.language empieza
// por «es»; si no, inglés). El botón «ES / EN» de arriba cambia el idioma y lo
// recuerda en localStorage. Los scripts usan T('es', 'en') para los textos
// dinámicos y PiDFlocale para las fechas.

(function () {
  'use strict';

  var CLAVE = 'pidf_idioma';
  var guardado = null;
  try { guardado = window.localStorage.getItem(CLAVE); } catch (e) { /* sin almacenamiento */ }

  var idioma = (guardado === 'es' || guardado === 'en')
    ? guardado
    : (String(navigator.language || 'es').toLowerCase().indexOf('es') === 0 ? 'es' : 'en');

  var otro = idioma === 'es' ? 'en' : 'es';

  window.PiDFlang = idioma;
  window.PiDFlocale = idioma === 'es' ? 'es-ES' : 'en-US';
  window.T = function (es, en) { return idioma === 'es' ? es : en; };

  function poner(selector, attr, sufijo) {
    var nodos = document.querySelectorAll(selector);
    for (var i = 0; i < nodos.length; i++) {
      var valor = nodos[i].getAttribute('data-' + idioma + '-' + sufijo);
      if (valor === null) valor = nodos[i].getAttribute('data-' + otro + '-' + sufijo);
      if (valor === null) continue;
      if (attr === 'html') nodos[i].innerHTML = valor;
      else nodos[i].setAttribute(attr, valor);
    }
  }

  function aplicar() {
    document.documentElement.lang = idioma;

    var textos = document.querySelectorAll('[data-es], [data-en]');
    for (var i = 0; i < textos.length; i++) {
      var valor = textos[i].getAttribute('data-' + idioma);
      if (valor === null) valor = textos[i].getAttribute('data-' + otro);
      if (valor !== null) textos[i].textContent = valor;
    }

    poner('[data-es-html], [data-en-html]', 'html', 'html');
    poner('[data-es-ph], [data-en-ph]', 'placeholder', 'ph');
    poner('[data-es-title], [data-en-title]', 'title', 'title');
    poner('[data-es-content], [data-en-content]', 'content', 'content');
    poner('[data-es-aria], [data-en-aria]', 'aria-label', 'aria');
  }

  function prepararBoton() {
    var boton = document.getElementById('cambiar-idioma');
    if (!boton) return;

    var marcas = boton.querySelectorAll('[data-idioma]');
    for (var i = 0; i < marcas.length; i++) {
      marcas[i].classList.toggle('activo', marcas[i].getAttribute('data-idioma') === idioma);
    }

    var titulo = window.T('Cambiar idioma', 'Change language');
    boton.setAttribute('title', titulo);
    boton.setAttribute('aria-label', titulo);

    boton.addEventListener('click', function () {
      try { window.localStorage.setItem(CLAVE, otro); } catch (e) { /* nada */ }
      location.reload();
    });
  }

  function iniciar() {
    aplicar();
    prepararBoton();
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', iniciar);
  } else {
    iniciar();
  }

  window.PiDFi18n = { idioma: idioma, locale: window.PiDFlocale, t: window.T, apply: aplicar };
})();
