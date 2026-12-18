package br.foco.bloqueador

import android.app.admin.DeviceAdminReceiver
import android.app.admin.DevicePolicyManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import br.foco.bloqueador.nucleo.RestauracaoAndroid

class FocoAdminReceiver : DeviceAdminReceiver() {
    override fun onDisableRequested(context: Context, intent: Intent): CharSequence? =
        RestauracaoAndroid.avisoAoRemoverAdmin(ControleGlobal.obter(context).bloqueioAtivo)

    companion object {
        private fun componente(contexto: Context) = ComponentName(contexto, FocoAdminReceiver::class.java)

        fun ativo(contexto: Context): Boolean =
            contexto.getSystemService(DevicePolicyManager::class.java).isAdminActive(componente(contexto))

        fun removerForaDaSessao(contexto: Context) {
            if (!ControleGlobal.obter(contexto).bloqueioAtivo) {
                contexto.getSystemService(DevicePolicyManager::class.java).removeActiveAdmin(componente(contexto))
            }
        }

        fun pedido(contexto: Context): Intent = Intent(DevicePolicyManager.ACTION_ADD_DEVICE_ADMIN)
            .putExtra(DevicePolicyManager.EXTRA_DEVICE_ADMIN, componente(contexto))
            .putExtra(DevicePolicyManager.EXTRA_ADD_EXPLANATION,
                "O Android exige que você remova a autorização de administrador antes de desinstalar o Foco.")
    }
}
