package br.foco.bloqueador

import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import androidx.compose.ui.test.onNodeWithText
import androidx.test.ext.junit.runners.AndroidJUnit4
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith

/** Prova no emulador (PLANO A00): o app abre e a tela inicial mostra "Foco". */
@RunWith(AndroidJUnit4::class)
class AppAbreTeste {

    @get:Rule
    val regra = createAndroidComposeRule<MainActivity>()

    @Test
    fun telaInicialMostraFoco() {
        regra.onNodeWithText("Foco").assertIsDisplayed()
    }
}
