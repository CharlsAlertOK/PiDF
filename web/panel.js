// Panel del usuario: licencia, dispositivos e historial de envíos.

(function () {
  'use strict';

  var barra = document.getElementById('barra');
  if (barra) {
    var pintarBarra = function () { barra.classList.toggle('pegada', window.scrollY > 8); };
    pintarBarra();
    window.addEventListener('scroll', pintarBarra, { passive: true });
  }

  if (!window.supabase || !window.PIDF_SUPABASE_URL) return;

  var cliente = window.supabase.createClient(window.PIDF_SUPABASE_URL, window.PIDF_SUPABASE_KEY);
  var aviso = document.getElementById('aviso');
  var texto = function (valor) {
    return valor === null || valor === undefined || valor === '' ? '—' : String(valor);
  };
  var fecha = function (valor) {
    return valor ? new Date(valor).toLocaleString('es-ES') : '—';
  };

  async function cargar() {
    var sesion = (await cliente.auth.getSession()).data.session;
    if (!sesion) {
      location.href = 'index.html';
      return;
    }

    document.getElementById('quien').textContent = sesion.user.email;

    var licencia = await cliente.rpc('my_license');
    if (licencia.error) {
      aviso.textContent = 'No se pudo leer la licencia: ' + licencia.error.message;
    } else {
      var fila = Array.isArray(licencia.data) ? licencia.data[0] : licencia.data;
      var esPro = fila && fila.plan === 'pro' && fila.status === 'active';
      var plan = document.getElementById('plan');
      plan.textContent = esPro ? 'Plan con licencia' : 'Plan gratuito';
      plan.className = 'insignia-plan ' + (esPro ? 'pro' : 'free');
      document.getElementById('detalle').textContent = esPro
        ? (fila.valid_until
          ? 'Activa hasta el ' + new Date(fila.valid_until).toLocaleDateString('es-ES')
          : 'Activa sin caducidad')
        : 'La nube está desactivada. Actívala cuando quieras imprimir a distancia.';
      if (esPro) document.getElementById('comprar').textContent = 'Ampliar o renovar la licencia';
    }

    var dispositivos = await cliente
      .from('devices')
      .select('name, platform, last_seen_at')
      .order('last_seen_at', { ascending: false })
      .limit(10);

    if (dispositivos.data && dispositivos.data.length) {
      document.getElementById('dispositivos').innerHTML = dispositivos.data
        .map(function (d) {
          return '<tr><td>' + texto(d.name) + '</td><td>' + texto(d.platform) + '</td><td>' + fecha(d.last_seen_at) + '</td></tr>';
        })
        .join('');
    }

    var trabajos = await cliente
      .from('print_jobs')
      .select('file_name, status, created_at')
      .order('created_at', { ascending: false })
      .limit(10);

    if (trabajos.data && trabajos.data.length) {
      document.getElementById('trabajos').innerHTML = trabajos.data
        .map(function (t) {
          return '<tr><td>' + texto(t.file_name) + '</td><td>' + texto(t.status) + '</td><td>' + fecha(t.created_at) + '</td></tr>';
        })
        .join('');
    }
  }

  document.getElementById('comprar').addEventListener('click', function () {
    aviso.textContent = 'La compra estará disponible muy pronto. Mientras tanto, escríbenos a main.techsolutions.llc@gmail.com.';
  });

  document.getElementById('clave-form').addEventListener('submit', async function (evento) {
    evento.preventDefault();
    var nueva = document.getElementById('clave-nueva').value;
    var repetida = document.getElementById('clave-repetir').value;
    var avisoClave = document.getElementById('aviso-clave');

    if (nueva.length < 6) {
      avisoClave.textContent = 'La contraseña debe tener 6 caracteres o más.';
      return;
    }

    if (nueva !== repetida) {
      avisoClave.textContent = 'Las dos contraseñas no coinciden.';
      return;
    }

    avisoClave.textContent = 'Guardando…';
    var resultado = await cliente.auth.updateUser({ password: nueva });
    avisoClave.textContent = resultado.error
      ? 'No se pudo cambiar: ' + resultado.error.message
      : 'Contraseña cambiada. Ya puedes usarla en la web y en la app.';

    if (!resultado.error) {
      document.getElementById('clave-nueva').value = '';
      document.getElementById('clave-repetir').value = '';
    }
  });

  document.getElementById('salir').addEventListener('click', async function () {
    await cliente.auth.signOut();
    location.href = 'index.html';
  });

  cargar();
})();
