# Eliminar un grupo: aviso y lista actualizada

Al confirmar la eliminación y recibir una respuesta exitosa de la API, la lista se vuelve a consultar y aparece el aviso **«Grupo de trabajo eliminado.»**, con icono de éxito.

## Comportamiento esperado

- **Confirmar:** se envía un solo DELETE a `/api/workgroups/{id}`. Después se recargan la lista y el total de páginas mediante la carga existente, conservando evento, filtro y página actual. La tarjeta eliminada desaparece; si no quedan resultados, se muestra el estado vacío existente.
- **Cancelar:** no se envía DELETE, no se recarga la lista y no aparece un aviso de éxito.
- **Error:** se conserva el mensaje de error existente, sin recargar, repetir el DELETE ni anunciar éxito.
- **404:** se mantiene la navegación existente a `/workGroups`, sin recarga ni aviso de eliminación exitosa.

El cambio está limitado a la respuesta visual y la actualización de la lista. No modifica la API, permisos, reglas de eliminación ni concurrencia de producción.

## Verificación automatizada

`WorkGroupDeletionUiTests` despacha el evento `onclick` registrado por el componente renderizado y simula JavaScript mediante `IJSRuntime`, completando el callback público de SweetAlert. Comprueba las consultas, las tarjetas renderizadas y el mensaje exacto enviado a SweetAlert en `Html`, incluido su icono.

- RED previo al cambio: 3 fallos de comportamiento y 3 casos correctos.
- Pruebas enfocadas: 6 correctas, 0 fallos, 0 omitidas.
- Suite completa: 136 correctas, 0 fallos, 0 omitidas.
- Compilación Release con analizadores: correcta, sin errores; permanecen las advertencias conocidas CS0649 y CS0414.

La clase de pruebas se ejecuta sin paralelismo porque SweetAlert comparte un diccionario estático de solicitudes pendientes; el clic tiene una espera máxima de 10 segundos. Esto no altera la configuración global de pruebas.

Estas comprobaciones no sustituyen una validación visual en navegador ni implican aprobación de revisión. Los intentos anteriores con errores del arnés y el timeout quedan registrados en el historial de ejecución.
