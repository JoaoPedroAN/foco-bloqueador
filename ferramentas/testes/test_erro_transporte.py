import unittest
from erro_transporte import classificar

class Transporte(unittest.TestCase):
    def test_winsock(self):
        self.assertEqual("PermissionError10013", classificar(OSError(10013, "negado")))
        self.assertEqual("ConnectionRefusedError10061", classificar(OSError(10061, "recusado")))
        self.assertEqual("OSError", classificar(OSError("desconhecido")))
        self.assertEqual("TimeoutError", classificar(TimeoutError()))
        self.assertEqual("PermissionError13", classificar(PermissionError(13, "negado")))

    def test_doh_exige_negacao_confirmada(self):
        from erro_transporte import confirmar_doh
        class ConnectError(Exception):
            pass
        for codigo in (0, 10061, 10060):
            self.assertEqual("ConnectError", confirmar_doh(ConnectError(), lambda: codigo))
        self.assertEqual("PermissionError10013", confirmar_doh(ConnectError(), lambda: 10013))
        self.assertEqual("ValueError", confirmar_doh(ValueError(), lambda: 10013))
