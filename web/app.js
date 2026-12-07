// Interacciones de la web de πDF: aparición al hacer scroll, barra pegajosa,
// demostración del recorte de etiqueta y el formulario de cuenta.

(function () {
  'use strict';

  // ----- barra con borde al bajar -----
  var barra = document.getElementById('barra');
  if (barra) {
    var pintarBarra = function () {
      barra.classList.toggle('pegada', window.scrollY > 8);
    };
    pintarBarra();
    window.addEventListener('scroll', pintarBarra, { passive: true });
  }

  // ----- aparición progresiva -----
  var aRevelar = Array.prototype.slice.call(document.querySelectorAll('.revelar'));
  var pendientes = aRevelar.slice();

  // Red de seguridad: si el observador no llega (salto de ancla, scroll muy rápido),
  // cualquier bloque que ya esté en pantalla se muestra igualmente.
  var revelarEnPantalla = function () {
    if (!pendientes.length) return;
    var alto = window.innerHeight;
    for (var i = pendientes.length - 1; i >= 0; i--) {
      var caja = pendientes[i].getBoundingClientRect();
      if (caja.top < alto - 30 && caja.bottom > 0) {
        pendientes[i].classList.add('visible');
        pendientes.splice(i, 1);
      }
    }
  };

  if ('IntersectionObserver' in window && aRevelar.length) {
    var observador = new IntersectionObserver(function (entradas) {
      entradas.forEach(function (entrada) {
        if (!entrada.isIntersecting) return;
        entrada.target.classList.add('visible');
        observador.unobserve(entrada.target);
      });
    }, { rootMargin: '0px 0px -6% 0px', threshold: 0.05 });

    aRevelar.forEach(function (elemento, indice) {
      elemento.style.transitionDelay = (indice % 3) * 70 + 'ms';
      observador.observe(elemento);
    });
  } else {
    aRevelar.forEach(function (elemento) { elemento.classList.add('visible'); });
    pendientes = [];
  }

  var turno = false;
  var alDesplazar = function () {
    if (turno || !pendientes.length) return;
    turno = true;
    window.requestAnimationFrame(function () {
      revelarEnPantalla();
      turno = false;
    });
  };

  window.addEventListener('scroll', alDesplazar, { passive: true });
  window.addEventListener('resize', alDesplazar);
  window.setTimeout(revelarEnPantalla, 400);

  // ----- demostración: detectar la etiqueta y enviarla -----
  var marco = document.getElementById('marco');
  var botonDetectar = document.getElementById('detectar');
  var botonEnviar = document.getElementById('enviar');
  var estado = document.getElementById('estado-demo');
  var impresora = document.getElementById('impresora');

  if (marco && botonDetectar && botonEnviar && estado) {
    botonDetectar.addEventListener('click', function () {
      impresora.classList.remove('visible');
      estado.textContent = 'Buscando bordes…';

      window.setTimeout(function () {
        marco.style.top = '8%';
        marco.style.left = '8%';
        marco.style.width = '46%';
        marco.style.height = '34%';
        estado.innerHTML = 'Etiqueta encontrada: <b>4 × 6 pulgadas</b> (10,2 × 15,2 cm). Ya puedes enviarla.';
        botonEnviar.disabled = false;
        botonDetectar.textContent = 'Volver a detectar';
      }, 420);
    });

    botonEnviar.addEventListener('click', function () {
      impresora.classList.add('visible');
      estado.textContent = 'Enviado. La impresora de etiquetas está imprimiendo solo el recorte.';
      botonEnviar.disabled = true;
    });
  }

  // ----- demostración: anotar y firmar -----
  var botonesMarca = document.querySelectorAll('[data-marca]');
  var estadoDoc = document.getElementById('estado-doc');

  if (botonesMarca.length && estadoDoc) {
    var mensajes = {
      resalte: 'Resaltado. La marca se guarda dentro del PDF.',
      subrayado: 'Subrayado. Se puede quitar cuando quieras.',
      firma: 'Firma estampada con la fecha de hoy.'
    };

    botonesMarca.forEach(function (boton) {
      boton.addEventListener('click', function () {
        var marca = boton.getAttribute('data-marca');
        var selectores = { resalte: '.resalte', subrayado: '.subrayado', firma: '.firma-svg' };
        var objetivo = document.querySelector(selectores[marca] || '.' + marca);
        if (!objetivo) return;
        objetivo.classList.toggle('activo');
        estadoDoc.textContent = objetivo.classList.contains('activo')
          ? mensajes[marca]
          : 'Marca quitada.';
      });
    });
  }

  // ----- enlaces de descarga según la versión publicada -----
  // Una URL fija (`releases/download/v0.1.0/archivo`) se queda vieja en cuanto sale otra
  // versión; se pasa siempre a `latest`, que GitHub resuelve solo.
  var simplificar = function (url) {
    return String(url).replace(
      /\/releases\/(?:download\/[^/]+\/|latest\/download\/)/,
      '/releases/latest/download/'
    );
  };

  if (window.supabase && window.PIDF_SUPABASE_URL) {
    var lectores = window.supabase.createClient(window.PIDF_SUPABASE_URL, window.PIDF_SUPABASE_KEY);
    lectores
      .from('releases')
      .select('version, win_x64_url, win_arm64_url, android_url')
      .eq('published', true)
      .order('created_at', { ascending: false })
      .limit(1)
      .then(function (res) {
        var ultima = res.data && res.data[0];
        if (!ultima) return;
        ['win_x64', 'win_arm64', 'android'].forEach(function (clave) {
          var enlace = document.querySelector('[data-descarga="' + clave + '"]');
          var url = ultima[clave + '_url'];
          if (enlace && url) enlace.href = simplificar(url);
        });
      });
  }

  // ----- cuenta -----
  var formulario = document.getElementById('entrar');
  if (!formulario || !window.supabase || !window.PIDF_SUPABASE_URL) return;

  var aviso = document.getElementById('aviso');
  var reenviar = document.getElementById('reenviar');
  var cliente = window.supabase.createClient(window.PIDF_SUPABASE_URL, window.PIDF_SUPABASE_KEY);

  var mostrar = function (texto, faltaConfirmar) {
    aviso.textContent = texto;
    reenviar.hidden = !faltaConfirmar;
  };

  var explicar = function (error) {
    if (!error) return '';
    var mensaje = (error.message || '').toLowerCase();
    if (mensaje.indexOf('invalid login') >= 0) return 'Correo o contraseña incorrectos.';
    if (mensaje.indexOf('email not confirmed') >= 0) return 'Falta confirmar el correo: busca el mensaje de πDF (mira también en spam) y pulsa el enlace.';
    if (mensaje.indexOf('already registered') >= 0) return 'Ese correo ya tiene cuenta. Prueba a entrar.';
    if (mensaje.indexOf('password') >= 0) return 'La contraseña debe tener 8 caracteres o más, con mayúsculas, minúsculas y números.';
    if (mensaje.indexOf('token') >= 0) return 'El código no es válido o ha caducado. Pide uno nuevo.';
    if (mensaje.indexOf('rate limit') >= 0 || mensaje.indexOf('too many') >= 0) return 'Demasiados intentos seguidos. Espera un minuto y vuelve a probar.';
    return error.message;
  };

  formulario.addEventListener('submit', async function (evento) {
    evento.preventDefault();
    aviso.textContent = 'Entrando…';
    var resultado = await cliente.auth.signInWithPassword({
      email: document.getElementById('correo').value.trim(),
      password: document.getElementById('clave').value
    });
    if (resultado.error) {
      mostrar(explicar(resultado.error), (resultado.error.message || '').toLowerCase().indexOf('email not confirmed') >= 0);
      return;
    }
    location.href = 'panel.html';
  });

  document.getElementById('crear').addEventListener('click', async function () {
    var correo = document.getElementById('correo').value.trim();
    var clave = document.getElementById('clave').value;
    if (!correo || clave.length < 8) {
      mostrar('Escribe un correo y una contraseña de 8 caracteres o más.', false);
      return;
    }
    mostrar('Creando cuenta…', false);
    var resultado = await cliente.auth.signUp({ email: correo, password: clave });
    if (resultado.error) {
      mostrar(explicar(resultado.error), false);
      return;
    }
    mostrar('Cuenta creada. Revisa tu correo para confirmarla y después entra.', false);
  });

  reenviar.addEventListener('click', async function () {
    var correo = document.getElementById('correo').value.trim();
    if (!correo) {
      mostrar('Escribe primero tu correo.', false);
      return;
    }
    mostrar('Enviando el correo…', false);
    var resultado = await cliente.auth.resend({ type: 'signup', email: correo });
    mostrar(resultado.error ? explicar(resultado.error) : 'Correo reenviado. Revisa tu bandeja (y el spam).', false);
  });

  // ----- recuperar la contraseña con un código de 6 dígitos -----

  var cajaRecuperar = document.getElementById('recuperar');

  document.getElementById('olvide').addEventListener('click', async function () {
    var correo = document.getElementById('correo').value.trim();
    if (!correo) {
      mostrar('Escribe tu correo arriba y vuelve a pulsar «¿Olvidaste tu contraseña?».', false);
      return;
    }
    mostrar('Enviando el código…', false);
    var resultado = await cliente.auth.resetPasswordForEmail(correo);
    if (resultado.error) {
      mostrar(explicar(resultado.error), false);
      return;
    }
    cajaRecuperar.hidden = false;
    mostrar('Código enviado. Revisa tu correo (mira también en spam).', false);
  });

  document.getElementById('cancelar-recuperar').addEventListener('click', function () {
    cajaRecuperar.hidden = true;
    mostrar('', false);
  });

  document.getElementById('cambiar').addEventListener('click', async function () {
    var correo = document.getElementById('correo').value.trim();
    var codigo = document.getElementById('codigo').value.trim();
    var nueva = document.getElementById('nueva').value;

    if (!/^\d{6}$/.test(codigo)) {
      mostrar('El código son 6 dígitos, tal y como viene en el correo.', false);
      return;
    }

    if (nueva.length < 8) {
      mostrar('La contraseña nueva debe tener 8 caracteres o más.', false);
      return;
    }

    mostrar('Comprobando el código…', false);
    var comprobado = await cliente.auth.verifyOtp({ email: correo, token: codigo, type: 'recovery' });
    if (comprobado.error) {
      mostrar('Código incorrecto o caducado. Pide otro y vuelve a intentarlo.', false);
      return;
    }

    var cambiada = await cliente.auth.updateUser({ password: nueva });
    if (cambiada.error) {
      mostrar('No se pudo cambiar: ' + cambiada.error.message, false);
      return;
    }

    mostrar('Contraseña cambiada. Entrando…', false);
    location.href = 'panel.html';
  });

  cliente.auth.getSession().then(function (resultado) {
    if (resultado.data.session) location.href = 'panel.html';
  });

  cliente.auth.onAuthStateChange(function (evento, sesion) {
    if (sesion && (evento === 'SIGNED_IN' || evento === 'INITIAL_SESSION')) location.href = 'panel.html';
  });
})();
