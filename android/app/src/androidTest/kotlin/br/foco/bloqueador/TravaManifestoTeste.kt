package br.foco.bloqueador

import android.Manifest
import android.content.ComponentName
import android.content.pm.PackageManager
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class TravaManifestoTeste {
    @Suppress("DEPRECATION")
    @Test fun DeviceAdminProtegidoEReceptorDeBootPrivado() {
        val app = InstrumentationRegistry.getInstrumentation().targetContext
        val pm = app.packageManager
        val admin = pm.getReceiverInfo(ComponentName(app.packageName, "br.foco.bloqueador.FocoAdminReceiver"), PackageManager.GET_META_DATA)
        assertEquals(Manifest.permission.BIND_DEVICE_ADMIN, admin.permission)
        val boot = pm.getReceiverInfo(ComponentName(app.packageName, "br.foco.bloqueador.FocoBootReceiver"), 0)
        assertFalse(boot.exported)
        assertFalse(boot.directBootAware)
    }
}
