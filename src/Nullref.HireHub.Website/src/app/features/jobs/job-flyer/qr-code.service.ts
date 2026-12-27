import { Injectable } from '@angular/core';
import { create } from 'qrcode';

/** A QR symbol ready to draw: `size` modules per side and one SVG path (`d`) covering every dark module. */
export interface QrSymbol {
  size: number;
  path: string;
}

/**
 * Encodes text as a QR symbol with the `qrcode` package (MIT), entirely in the browser: nothing about the
 * job or the URL is sent anywhere. The result is a plain SVG path (not an `innerHTML` string), so the flyer
 * needs no sanitizer bypass and the print output stays vector-sharp at any size.
 */
@Injectable({ providedIn: 'root' })
export class QrCodeService {
  /** Error-correction level M (about 15% damage tolerated): a good balance for a printed sheet that may be
   *  photocopied or pinned to a wall, without making the symbol dense enough to be hard to scan. */
  symbol(text: string): QrSymbol {
    const { modules } = create(text, { errorCorrectionLevel: 'M' });
    const size = modules.size;
    let path = '';
    for (let row = 0; row < size; row++) {
      for (let col = 0; col < size; col++) {
        if (modules.get(row, col)) {
          path += `M${col} ${row}h1v1h-1z`;
        }
      }
    }
    return { size, path };
  }
}
