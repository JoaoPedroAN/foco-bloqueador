"""Contrato independente para a página externa observada no AVD."""
import unittest
from brave_pagina import pagina_brave


class PaginaBraveTeste(unittest.TestCase):
    def setUp(self):
        pacote = "com.brave.browser"
        self.barra = {"package": pacote, "resource-id": pacote + ":id/url_bar", "text": "example.com"}
        self.corpo = {"package": pacote, "text": "This domain is for use in documentation examples without needing permission. This is not a service; avoid relying on it for testing and monitoring purposes."}

    def test_origem_e_corpo_sem_titulo(self):
        self.assertTrue(pagina_brave([self.barra, self.corpo]))

    def test_nao_aceita_titulo_isolado(self):
        self.assertFalse(pagina_brave([{"text": "Example Domain"}]))

    def test_origem_divergente(self):
        for texto in ["example.com.outro", "outro.org/?q=example.com", "example.com@outro.org"]:
            self.assertFalse(pagina_brave([dict(self.barra, text=texto), self.corpo]))

    def test_pacote_ou_campo_divergente(self):
        self.assertFalse(pagina_brave([self.barra, dict(self.corpo, package="outro")]))
        self.assertFalse(pagina_brave([dict(self.barra, **{"resource-id": "titulo"}), self.corpo]))
        self.assertFalse(pagina_brave([self.barra]))


if __name__ == "__main__":
    unittest.main(verbosity=2)
