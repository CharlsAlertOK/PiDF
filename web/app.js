// Interacciones de la web de πDF: aparición al hacer scroll, barra pegajosa,
// demostración del recorte de etiqueta y el formulario de cuenta.

(function () {
  'use strict';

  var T = window.T || function (es) { return es; };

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
      estado.textContent = T('Buscando bordes…', 'Looking for edges…');

      window.setTimeout(function () {
        marco.style.top = '8%';
        marco.style.left = '8%';
        marco.style.width = '46%';
        marco.style.height = '34%';
        estado.innerHTML = T(
          'Etiqueta encontrada: <b>4 × 6 pulgadas</b> (10,2 × 15,2 cm). Ya puedes enviarla.',
          'Label found: <b>4 × 6 inches</b> (10.2 × 15.2 cm). You can send it now.'
        );
        botonEnviar.disabled = false;
        botonDetectar.textContent = T('Volver a detectar', 'Detect again');
      }, 420);
    });

    botonEnviar.addEventListener('click', function () {
      impresora.classList.add('visible');
      estado.textContent = T('Enviado. La impresora de etiquetas está imprimiendo solo el recorte.', 'Sent. The label printer is printing just the crop.');
      botonEnviar.disabled = true;
    });
  }

  // ----- demostración: anotar y firmar -----
  var botonesMarca = document.querySelectorAll('[data-marca]');
  var estadoDoc = document.getElementById('estado-doc');

  if (botonesMarca.length && estadoDoc) {
    var mensajes = {
      resalte: T('Resaltado. La marca se guarda dentro del PDF.', 'Highlighted. The mark is saved inside the PDF.'),
      subrayado: T('Subrayado. Se puede quitar cuando quieras.', 'Underlined. You can remove it whenever you like.'),
      firma: T('Firma estampada con la fecha de hoy.', "Signature stamped with today's date.")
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
          : T('Marca quitada.', 'Mark removed.');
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
    if (mensaje.indexOf('invalid login') >= 0) return T('Correo o contraseña incorrectos.', 'Wrong email or password.');
    if (mensaje.indexOf('email not confirmed') >= 0) return T('Falta confirmar el correo: busca el mensaje de πDF (mira también en spam) y pulsa el enlace.', 'Your email is not confirmed yet: look for the πDF message (check spam too) and click the link.');
    if (mensaje.indexOf('already registered') >= 0) return T('Ese correo ya tiene cuenta. Prueba a entrar.', 'That email already has an account. Try signing in.');
    if (mensaje.indexOf('password') >= 0) return T('La contraseña debe tener 8 caracteres o más, con mayúsculas, minúsculas y números.', 'The password must be 8 characters or more, with upper-case, lower-case letters and numbers.');
    if (mensaje.indexOf('token') >= 0) return T('El código no es válido o ha caducado. Pide uno nuevo.', 'The code is invalid or has expired. Request a new one.');
    if (mensaje.indexOf('rate limit') >= 0 || mensaje.indexOf('too many') >= 0) return T('Demasiados intentos seguidos. Espera un minuto y vuelve a probar.', 'Too many attempts in a row. Wait a minute and try again.');
    return error.message;
  };

  formulario.addEventListener('submit', async function (evento) {
    evento.preventDefault();
    aviso.textContent = T('Entrando…', 'Signing in…');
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
      mostrar(T('Escribe un correo y una contraseña de 8 caracteres o más.', 'Type an email and a password of 8 characters or more.'), false);
      return;
    }
    mostrar(T('Creando cuenta…', 'Creating account…'), false);
    var resultado = await cliente.auth.signUp({ email: correo, password: clave });
    if (resultado.error) {
      mostrar(explicar(resultado.error), false);
      return;
    }
    mostrar(T('Cuenta creada. Revisa tu correo para confirmarla y después entra.', 'Account created. Check your email to confirm it, then sign in.'), false);
  });

  reenviar.addEventListener('click', async function () {
    var correo = document.getElementById('correo').value.trim();
    if (!correo) {
      mostrar(T('Escribe primero tu correo.', 'Type your email first.'), false);
      return;
    }
    mostrar(T('Enviando el correo…', 'Sending the email…'), false);
    var resultado = await cliente.auth.resend({ type: 'signup', email: correo });
    mostrar(resultado.error ? explicar(resultado.error) : T('Correo reenviado. Revisa tu bandeja (y el spam).', 'Email resent. Check your inbox (and spam).'), false);
  });

  // ----- recuperar la contraseña con un código de 6 dígitos -----

  var cajaRecuperar = document.getElementById('recuperar');

  document.getElementById('olvide').addEventListener('click', async function () {
    var correo = document.getElementById('correo').value.trim();
    if (!correo) {
      mostrar(T('Escribe tu correo arriba y vuelve a pulsar «¿Olvidaste tu contraseña?».', 'Type your email above and press “Forgot your password?” again.'), false);
      return;
    }
    mostrar(T('Enviando el código…', 'Sending the code…'), false);
    var resultado = await cliente.auth.resetPasswordForEmail(correo);
    if (resultado.error) {
      mostrar(explicar(resultado.error), false);
      return;
    }
    cajaRecuperar.hidden = false;
    mostrar(T('Código enviado. Revisa tu correo (mira también en spam).', 'Code sent. Check your email (check spam too).'), false);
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
      mostrar(T('El código son 6 dígitos, tal y como viene en el correo.', 'The code is 6 digits, exactly as it appears in the email.'), false);
      return;
    }

    if (nueva.length < 8) {
      mostrar(T('La contraseña nueva debe tener 8 caracteres o más.', 'The new password must be 8 characters or more.'), false);
      return;
    }

    mostrar(T('Comprobando el código…', 'Checking the code…'), false);
    var comprobado = await cliente.auth.verifyOtp({ email: correo, token: codigo, type: 'recovery' });
    if (comprobado.error) {
      mostrar(T('Código incorrecto o caducado. Pide otro y vuelve a intentarlo.', 'Wrong or expired code. Request another one and try again.'), false);
      return;
    }

    var cambiada = await cliente.auth.updateUser({ password: nueva });
    if (cambiada.error) {
      mostrar(T('No se pudo cambiar: ', 'Could not change it: ') + cambiada.error.message, false);
      return;
    }

    mostrar(T('Contraseña cambiada. Entrando…', 'Password changed. Signing in…'), false);
    location.href = 'panel.html';
  });

  cliente.auth.getSession().then(function (resultado) {
    if (resultado.data.session) location.href = 'panel.html';
  });

  cliente.auth.onAuthStateChange(function (evento, sesion) {
    if (sesion && (evento === 'SIGNED_IN' || evento === 'INITIAL_SESSION')) location.href = 'panel.html';
  });
})();
