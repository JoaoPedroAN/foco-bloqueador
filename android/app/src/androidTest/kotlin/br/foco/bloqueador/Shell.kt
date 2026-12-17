package br.foco.bloqueador

import android.app.UiAutomation
import android.os.ParcelFileDescriptor
import androidx.test.platform.app.InstrumentationRegistry

/**
 * Comandos de shell nos testes. `executeShellCommand` devolve na hora e o comando roda por trás; por isso lemos a saída
 * ATÉ O FIM antes de seguir (senão o teste confere o resultado antes de o comando terminar: foi a provável causa do
 * vermelho intermitente do run 50067021510). A flag mantém ligados os serviços de Acessibilidade durante o teste.
 */
object Shell {
    private val ua: UiAutomation
        get() = InstrumentationRegistry.getInstrumentation()
            .getUiAutomation(UiAutomation.FLAG_DONT_SUPPRESS_ACCESSIBILITY_SERVICES)

    fun foto(nome: String) {
        // Apenas no emulador descartável. Aguardar a composição antes do screencap.
        Thread.sleep(1000)
        executar("screencap -p /data/local/tmp/a03/$nome.png")
    }

    fun executar(comando: String): String =
        ParcelFileDescriptor.AutoCloseInputStream(ua.executeShellCommand(comando)).use { it.readBytes().toString(Charsets.UTF_8) }
}
