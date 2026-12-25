import React, { useEffect, useRef, useState } from 'react';
import {
  ActivityIndicator, Image, Modal, Pressable, ScrollView, StyleSheet, Text,
  TextInput, useWindowDimensions, View, StatusBar,
  Platform, Linking, AppState, LayoutChangeEvent,
} from 'react-native';
import { requireOptionalNativeModule } from 'expo';
import { MaterialCommunityIcons } from '@expo/vector-icons';
import AsyncStorage from '@react-native-async-storage/async-storage';
import * as Haptics from 'expo-haptics';
import { useKeepAwake } from 'expo-keep-awake';
import * as NavigationBar from 'expo-navigation-bar';
import * as ScreenOrientation from 'expo-screen-orientation';

type Button = {
  id: string; label: string; icon: string; color: string; category?: string; iconUrl?: string | null;
  action: { type: string; target?: string };
};
type Config = { categories?: string[]; buttons: Button[]; audioDevices: string[] };
type AudioState = { micMuted: boolean | null; soundMuted: boolean | null; output: string | null };
type Metrics = {
  cpu: number; gpu: number | null; ramUsed: number; ramTotal: number; temp: number | null;
};
const DEFAULT_ADDRESS = '192.168.1.100:3001';
const USB_ADDRESS = '127.0.0.1:3001';
const STORAGE_KEY = 'stream-flow-address';
const MODE_KEY = 'stream-flow-connection-mode';
const MANUAL_KEY = 'stream-flow-manual-address';
const CODE_KEY = 'stream-flow-pairing-code';
const CODE_HEADER = 'X-Stream-Flow-Code';
// React Native accepts request headers as a third argument, which the browser types leave out.
const NativeWebSocket = WebSocket as unknown as new (
  url: string, protocols: null, options: { headers: Record<string, string> }) => WebSocket;
function cleanCode(value: string) {
  const code = value.toUpperCase().replace(/[\s-]/g, '');
  return /^[A-Z0-9]{10}$/.test(code) ? code : null;
}
type ConnectionMode = 'auto' | 'manual' | 'usb';
const modes: { id: ConnectionMode; label: string; icon: string }[] = [
  { id: 'auto', label: 'Wi-Fi Auto', icon: 'wifi' },
  { id: 'manual', label: 'Wi-Fi Manual', icon: 'ip-network-outline' },
  { id: 'usb', label: 'USB', icon: 'usb' },
];
type DiscoveredServer = { address: string; name: string };
const discovery = Platform.OS === 'android' ? requireOptionalNativeModule<{
  start(): void; stop(): void; getServers(): DiscoveredServer[];
}>('StreamFlowDiscovery') : null;

function Icon({ name, size = 22, color = '#dce6f4' }: { name: string; size?: number; color?: string }) {
  return <MaterialCommunityIcons name={name as React.ComponentProps<typeof MaterialCommunityIcons>['name']} size={size} color={color} />;
}

export default function App() {
  useKeepAwake();
  const { width } = useWindowDimensions();
  const [address, setAddress] = useState('');
  const [draft, setDraft] = useState('');
  const [mode, setMode] = useState<ConnectionMode | null>(null);
  const [draftMode, setDraftMode] = useState<ConnectionMode>('manual');
  const [manualAddress, setManualAddress] = useState(DEFAULT_ADDRESS);
  const [settings, setSettings] = useState(false);
  const [settingsError, setSettingsError] = useState('');
  const [config, setConfig] = useState<Config | null>(null);
  const [gridSize, setGridSize] = useState({ width: 0, height: 0 });
  const [connected, setConnected] = useState(false);
  const [audio, setAudio] = useState<AudioState | null>(null);
  const [metrics, setMetrics] = useState<Metrics | null>(null);
  const [notice, setNotice] = useState('');
  const [busy, setBusy] = useState<string | null>(null);
  const [code, setCode] = useState('');
  const [draftCode, setDraftCode] = useState('');
  const [needsCode, setNeedsCode] = useState(false);
  const [servers, setServers] = useState<DiscoveredServer[]>([]);
  const addressRef = useRef('');
  addressRef.current = address;
  const noticeTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  useEffect(() => {
    if (Platform.OS === 'android') {
      NavigationBar.setVisibilityAsync('hidden');
    }
    ScreenOrientation.lockAsync(ScreenOrientation.OrientationLock.LANDSCAPE);
  }, []);

  function notify(message: string) {
    setNotice(message);
    if (noticeTimer.current) clearTimeout(noticeTimer.current);
    noticeTimer.current = setTimeout(() => setNotice(''), 3500);
  }
  useEffect(() => {
    let active = true;
    function addressFromLink(url: string | null | undefined) {
      if (!url || !url.startsWith('streamflow://connect?')) return null;
      const match = /[?&]address=([^&]+)/.exec(url);
      if (!match) return null;
      try {
        const value = decodeURIComponent(match[1]);
        return /^[a-zA-Z0-9.-]+(:\d{1,5})?$/.test(value) ? (value.includes(':') ? value : value + ':3001') : null;
      } catch { return null; }
    }
    async function applyLink(url: string | null | undefined) {
      const value = addressFromLink(url);
      if (!value || !active) return;
      const nextMode = value === USB_ADDRESS ? 'usb' : 'manual';
      const linkCode = cleanCode(/[?&]code=([^&]+)/.exec(url || '')?.[1] || '');
      await AsyncStorage.multiSet([[STORAGE_KEY, value], [MODE_KEY, nextMode],
        ...(nextMode === 'manual' ? [[MANUAL_KEY, value] as [string, string]] : []),
        ...(linkCode ? [[CODE_KEY, linkCode] as [string, string]] : [])]);
      if (active) {
        if (linkCode) { setCode(linkCode); setDraftCode(linkCode); }
        setMode(nextMode); setDraftMode(nextMode); setAddress(value);
        if (nextMode === 'manual') { setManualAddress(value); setDraft(value); }
        setSettings(false);
      }
    }
    Promise.all([AsyncStorage.multiGet([STORAGE_KEY, MODE_KEY, MANUAL_KEY, CODE_KEY]), Linking.getInitialURL()]).then(async ([entries, url]) => {
      if (!active) return;
      const savedCode = entries.find(([key]) => key === CODE_KEY)?.[1] || '';
      setCode(savedCode); setDraftCode(savedCode);
      if (addressFromLink(url)) { await applyLink(url); return; }
      const saved = Object.fromEntries(entries) as Record<string, string | null>;
      const oldAddress = saved[STORAGE_KEY];
      const storedMode = saved[MODE_KEY];
      let nextMode: ConnectionMode = storedMode === 'auto' || storedMode === 'manual' || storedMode === 'usb'
        ? storedMode : oldAddress ? (oldAddress === USB_ADDRESS ? 'usb' : 'manual') : discovery ? 'auto' : 'manual';
      if (nextMode === 'auto' && !discovery) nextMode = 'manual';
      const manual = saved[MANUAL_KEY] || (oldAddress && oldAddress !== USB_ADDRESS ? oldAddress : DEFAULT_ADDRESS);
      setManualAddress(manual); setDraft(manual); setMode(nextMode); setDraftMode(nextMode);
      setAddress(nextMode === 'usb' ? USB_ADDRESS : nextMode === 'manual' ? manual : oldAddress || '');
      if (!oldAddress && nextMode === 'manual') setSettings(true);
    }).catch(() => {
      if (active) { setMode('manual'); setDraftMode('manual'); setDraft(DEFAULT_ADDRESS); setAddress(DEFAULT_ADDRESS); setSettings(true); }
    });
    const subscription = Linking.addEventListener('url', event => { applyLink(event.url).catch(() => {}); });
    return () => { active = false; subscription.remove(); if (noticeTimer.current) clearTimeout(noticeTimer.current); };
  }, []);

  useEffect(() => {
    if (!discovery || mode !== 'auto') { setServers([]); return; }
    let timer: ReturnType<typeof setInterval> | undefined;
    function poll() {
      try {
        const found = discovery!.getServers();
        setServers(found);
        if (found.length) {
          const value = found.find(server => server.address === addressRef.current)?.address || found[0].address;
          if (value !== addressRef.current) {
            setAddress(value);
            AsyncStorage.setItem(STORAGE_KEY, value).catch(() => {});
          }
        }
      } catch { /* Discovery is optional. */ }
    }
    function stop() {
      if (timer) clearInterval(timer);
      timer = undefined;
      try { discovery!.stop(); } catch {}
    }
    function start() {
      stop();
      try { discovery!.start(); poll(); timer = setInterval(poll, 2000); } catch {}
    }
    if (AppState.currentState === 'active') start();
    const subscription = AppState.addEventListener('change', state => {
      if (state === 'active') start(); else stop();
    });
    return () => { subscription.remove(); stop(); };
  }, [mode]);

  useEffect(() => {
    setConnected(false);
    setConfig(null);
    setAudio(null);
    setMetrics(null);
    setNeedsCode(false);
    if (!address) return;
    let stopped = false;
    let socket: WebSocket | null = null;
    let retry: ReturnType<typeof setTimeout> | undefined;
    const base = 'http://' + address;
    const headers = { [CODE_HEADER]: code };
    async function connect() {
      if (stopped) return;
      // A failed WebSocket handshake hides its status, so check the pairing code over HTTP first.
      const abort = new AbortController();
      const timeout = setTimeout(() => abort.abort(), 8000);
      try {
        const response = await fetch(base + '/api/config', { headers, signal: abort.signal });
        if (stopped) return;
        if (response.status === 401) { setNeedsCode(true); return; }
        if (!response.ok) throw new Error('Config unavailable');
      } catch {
        if (!stopped) retry = setTimeout(connect, 2500);
        return;
      } finally { clearTimeout(timeout); }
      socket = new NativeWebSocket('ws://' + address + '/ws', null, { headers });
      socket.onmessage = event => {
        if (stopped) return;
        try {
          const message = JSON.parse(String(event.data));
          if (message.type === 'audio') setAudio(message.data);
          if (message.type === 'metrics') setMetrics(message.data);
          if (message.type === 'config' && Array.isArray(message.data?.buttons)) {
            const data: Config = message.data;
            setConfig(data);
            setConnected(true);
          }
        } catch { /* Ignore incomplete messages. */ }
      };
      socket.onerror = () => { socket?.close(); };
      socket.onclose = () => {
        if (stopped) return;
        setConnected(false);
        retry = setTimeout(connect, 2500);
      };
    }
    connect();
    return () => {
      stopped = true;
      if (retry) clearTimeout(retry);
      socket?.close();
    };
  }, [address, code]);

  useEffect(() => {
    if (!needsCode) return;
    openSettings();
    setSettingsError('Enter the pairing code from the Phone page on the PC, or scan its QR code.');
  }, [needsCode]);

  function openSettings() {
    setDraftMode(mode || 'manual');
    setDraft(manualAddress);
    setDraftCode(code);
    setSettingsError('');
    setSettings(true);
  }
  async function saveConnection() {
    let nextAddress = '';
    const nextCode = cleanCode(draftCode);
    if (draftCode.trim() && !nextCode) { setSettingsError('The pairing code has 10 letters and digits.'); return; }
    if (draftMode === 'manual') {
      const value = draft.trim().replace(/^https?:\/\//, '').replace(/\/$/, '');
      if (!/^[a-zA-Z0-9.-]+(:\d{1,5})?$/.test(value)) {
        setSettingsError('Enter a PC address such as 192.168.1.10:3001'); return;
      }
      nextAddress = value.includes(':') ? value : value + ':3001';
    } else if (draftMode === 'usb') nextAddress = USB_ADDRESS;
    else {
      if (!discovery) { setSettingsError('Wi-Fi Auto requires an Android development build.'); return; }
      nextAddress = servers.find(server => server.address === address)?.address || servers[0]?.address || '';
    }
    const entries: [string, string][] = [[MODE_KEY, draftMode], [STORAGE_KEY, nextAddress], [CODE_KEY, nextCode || '']];
    if (draftMode === 'manual') entries.push([MANUAL_KEY, nextAddress]);
    await AsyncStorage.multiSet(entries);
    if (draftMode === 'manual') { setManualAddress(nextAddress); setDraft(nextAddress); }
    setMode(draftMode); setAddress(nextAddress); setCode(nextCode || '');
    setSettings(false);
  }
  async function selectServer(server: DiscoveredServer) {
    try {
      const nextCode = cleanCode(draftCode) || code;
      await AsyncStorage.multiSet([[STORAGE_KEY, server.address], [CODE_KEY, nextCode]]);
      setAddress(server.address); setCode(nextCode);
      setSettings(false);
    } catch { setSettingsError('Could not save the selected PC.'); }
  }
  async function pressButton(button: Button) {
    if (!connected || busy) return;
    Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Light).catch(() => {});
    setBusy(button.id);
    try {
      const response = await fetch('http://' + address + '/api/actions/' + encodeURIComponent(button.id),
        { method: 'POST', headers: { [CODE_HEADER]: code } });
      if (!response.ok) {
        const body = await response.json();
        throw new Error(body.error || 'Action failed');
      }
    } catch (error) {
      notify(error instanceof Error ? error.message : 'Action failed');
    } finally { setBusy(null); }
  }
  function isMuted(button: Button) {
    return button.action.type === 'toggle' &&
      ((button.action.target === 'mic' && audio?.micMuted === true) ||
       (button.action.target === 'sound' && audio?.soundMuted === true));
  }
  const gridWidth = gridSize.width || width;
  const columns = Math.max(1, Math.floor((gridWidth - 32 + 10) / 135));
  const availableHeight = Math.max(0, gridSize.height - 16);
  const rowsWithoutDots = Math.max(1, Math.floor((availableHeight + 10) / 110));
  const needsDots = (config?.buttons.length || 0) > columns * rowsWithoutDots;
  const rows = needsDots ? Math.max(1, Math.floor((availableHeight - 24 + 10) / 110)) : rowsWithoutDots;
  const capacity = columns * rows;
  const buttons = config?.buttons || [];
  const pageCount = Math.ceil(buttons.length / capacity);
  function measureGrid(event: LayoutChangeEvent) {
    const { width: nextWidth, height } = event.nativeEvent.layout;
    setGridSize(previous => previous.width === nextWidth && previous.height === height
      ? previous : { width: nextWidth, height });
  }

  return (
    <View style={styles.screen}>
      <StatusBar hidden />
      <View style={styles.top}>
        <View style={styles.brand}>
          <Image source={require('./assets/icon.png')} style={styles.brandIcon} />
          <View><Text style={styles.brandTitle}>STREAM FLOW</Text><Text style={styles.subtle}>Desktop deck</Text></View>
        </View>
        <View style={styles.stats}>
          <Stat label="CPU" value={metrics ? metrics.cpu + '%' : '—'} />
          <Stat label="GPU" value={metrics?.gpu != null ? metrics.gpu + '%' : metrics ? 'N/A' : '—'} />
          <Stat label="RAM" value={metrics ? metrics.ramUsed + '/' + metrics.ramTotal + ' GB' : '—'} />
          <Stat label="GPU TEMP" value={metrics?.temp != null ? metrics.temp + '°C' : metrics ? 'N/A' : '—'} />
        </View>
        <View style={styles.connection}>
          <View style={[styles.dot, { backgroundColor: connected ? '#4ade80' : '#f87171' }]} />
          <Text style={styles.status}>{connected ? 'Online' : 'Offline'}</Text>
          <Pressable accessibilityLabel="Connection settings" onPress={openSettings} style={styles.settingsButton}>
            <Icon name="cog-outline" size={23} />
          </Pressable>
        </View>
      </View>
      {config ? <View style={styles.gridArea} onLayout={measureGrid}>
        {gridSize.height > 0 && <PagedGrid key={`${gridWidth}:${capacity}:${pageCount}`}
          width={gridWidth} columns={columns} capacity={capacity} pageCount={pageCount}>
        {buttons.map(button => {
          const muted = isMuted(button);
          return <Pressable key={button.id} accessibilityRole="button" disabled={!connected || !!busy}
            onPress={() => pressButton(button)}
            style={({ pressed }) => [styles.tile, {
              width: (gridWidth - 32 - (columns - 1) * 10) / columns,
              backgroundColor: muted ? '#692c36' : '#1c2635',
              borderColor: muted ? '#ef6473' : '#344257',
              opacity: pressed ? 0.72 : 1,
            }]}>
            <View style={[styles.tileIcon, { backgroundColor: muted ? '#a33d4b' : button.color }]}>
              <ButtonGlyph button={button} address={address} />
            </View>
            <Text style={styles.tileLabel}>{button.label}</Text>
            {button.action.type === 'audioCycle' && audio?.output && <Text numberOfLines={1} style={styles.tileDetail}>{audio.output}</Text>}
            {muted && <Text style={styles.tileDetail}>Muted</Text>}
          </Pressable>;
        })}
        </PagedGrid>}
      </View> : <View style={styles.empty}>
        <ActivityIndicator color="#90b8ff" />
        <Text style={styles.emptyTitle}>{needsCode ? 'Pairing code needed' : 'Waiting for PC'}</Text>
        <Text style={styles.subtle}>{address || (mode === 'auto' ? 'Searching on Wi-Fi…' : 'Loading settings')}</Text>
      </View>}
      {!!notice && <View style={styles.notice}><Text style={styles.noticeText}>{notice}</Text></View>}
      <Modal visible={settings} transparent animationType="fade" onRequestClose={() => setSettings(false)}>
        <View style={styles.overlay}>
          <View style={styles.dialog}>
           <ScrollView keyboardShouldPersistTaps="handled">
            <Text style={styles.dialogTitle}>Connection settings</Text>
            <Text style={styles.dialogText}>Choose how to connect to your PC.</Text>
            <View style={styles.modeOptions}>
              {modes.map(option => <Pressable key={option.id} accessibilityRole="button"
                accessibilityState={{ selected: draftMode === option.id }}
                onPress={() => { setDraftMode(option.id); setSettingsError(''); }}
                style={[styles.modeOption, draftMode === option.id && styles.modeSelected]}>
                <Icon name={option.icon} size={21} color={draftMode === option.id ? '#a9c8ff' : '#aebed0'} />
                <Text style={[styles.modeLabel, draftMode === option.id && styles.selectedText]}>{option.label}</Text>
              </Pressable>)}
            </View>
            {draftMode === 'manual' && <>
              <Text style={styles.dialogText}>Enter the Windows PC address and port.</Text>
              <TextInput value={draft} onChangeText={setDraft} autoCapitalize="none" autoCorrect={false}
                placeholder="192.168.1.10:3001" placeholderTextColor="#8293aa" style={styles.input} />
            </>}
            {draftMode === 'auto' && <>
              <Text style={styles.dialogText}>{discovery
                ? (servers.length ? 'Discovered PCs' : 'Waiting for a PC on the same Wi-Fi network.')
                : 'Automatic discovery requires the Android development build. Use Wi-Fi Manual in Expo Go.'}</Text>
              {mode === 'auto' && servers.map(server => <Pressable key={server.address} style={styles.serverOption}
                onPress={() => selectServer(server)}>
                <Text style={styles.tabText}>{server.address === address ? '✓ ' : ''}{server.name} · {server.address}</Text>
              </Pressable>)}
            </>}
            {draftMode === 'usb' && <Text style={styles.dialogText}>
              Connect through USB using {USB_ADDRESS}. Set up adb reverse on the PC first.
            </Text>}
            <Text style={styles.dialogText}>Pairing code from the PC's Phone page</Text>
            <TextInput value={draftCode} onChangeText={setDraftCode} autoCapitalize="characters" autoCorrect={false}
              placeholder="ABCDE23456" placeholderTextColor="#8293aa" style={styles.input} />
            {!!settingsError && <Text style={styles.errorText}>{settingsError}</Text>}
            <View style={styles.dialogActions}>
              <Pressable onPress={() => setSettings(false)} style={styles.cancel}><Text style={styles.tabText}>Cancel</Text></Pressable>
              <Pressable onPress={() => { saveConnection().catch(() => setSettingsError('Could not save settings.')); }} style={styles.save}>
                <Text style={styles.saveText}>Save</Text>
              </Pressable>
            </View>
           </ScrollView>
          </View>
        </View>
      </Modal>
    </View>
  );
}

function ButtonGlyph({ button, address }: { button: Button; address: string }) {
  const uri = button.iconUrl
    ? (button.iconUrl.startsWith('/') ? `http://${address}${button.iconUrl}` : button.iconUrl)
    : '';
  const [failedUri, setFailedUri] = useState('');
  return uri && uri !== failedUri
    ? <Image source={{ uri }} style={styles.realIcon} resizeMode="contain" onError={() => setFailedUri(uri)} />
    : <Icon name={button.icon || 'view-grid'} size={29} color="#ffffff" />;
}

function PagedGrid({ width, columns, capacity, pageCount, children }: {
  width: number; columns: number; capacity: number; pageCount: number; children: React.ReactNode;
}) {
  const [page, setPage] = useState(0);
  const scroll = useRef<React.ComponentRef<typeof ScrollView>>(null);
  const tiles = React.Children.toArray(children);
  return <View style={styles.pager}>
    <ScrollView ref={scroll} horizontal pagingEnabled showsHorizontalScrollIndicator={false}
      scrollEnabled={pageCount > 1} style={styles.pagerScroll}
      onMomentumScrollEnd={event => {
        const index = Math.round(event.nativeEvent.contentOffset.x / width);
        setPage(Math.max(0, Math.min(pageCount - 1, index)));
      }}>
      {Array.from({ length: pageCount }, (_, index) =>
        <View key={index} style={[styles.gridPage, { width }]}>
          {tiles.slice(index * capacity, (index + 1) * capacity)}
        </View>)}
    </ScrollView>
    {pageCount > 1 && <View style={styles.pageDots}>
      {Array.from({ length: pageCount }, (_, index) =>
        <Pressable key={index} accessibilityLabel={`Page ${index + 1} of ${pageCount}`}
          accessibilityState={{ selected: page === index }}
          onPress={() => scroll.current?.scrollTo({ x: index * width, animated: true })}
          style={[styles.pageDot, page === index && styles.activePageDot]} />)}
    </View>}
  </View>;
}

function Stat({ label, value }: { label: string; value: string }) {
  return <View style={styles.stat}><Text style={styles.statLabel}>{label}</Text><Text style={styles.statValue}>{value}</Text></View>;
}

const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: '#101722' },
  top: { minHeight: 65, paddingHorizontal: 16, paddingVertical: 8, flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', borderBottomWidth: 1, borderColor: '#283548' },
  brand: { flexDirection: 'row', alignItems: 'center', gap: 9 },
  brandIcon: { width: 36, height: 36, borderRadius: 10 },
  brandTitle: { color: '#edf4ff', fontSize: 13, fontWeight: '800', letterSpacing: 1.2 },
  subtle: { color: '#8fa0b6', fontSize: 12 },
  stats: { flexDirection: 'row', gap: 12 },
  stat: { alignItems: 'center' },
  statLabel: { color: '#8394aa', fontSize: 9, fontWeight: '700', letterSpacing: 0.8 },
  statValue: { color: '#e5edf8', fontSize: 14, fontWeight: '700' },
  connection: { flexDirection: 'row', alignItems: 'center', gap: 7 },
  dot: { width: 9, height: 9, borderRadius: 5 },
  status: { color: '#aebed0', fontSize: 12 },
  settingsButton: { width: 36, height: 36, borderRadius: 10, backgroundColor: '#202c3c', alignItems: 'center', justifyContent: 'center', marginLeft: 3 },
  gridArea: { flex: 1 },
  pager: { flex: 1 },
  pagerScroll: { flex: 1 },
  gridPage: { paddingHorizontal: 16, paddingVertical: 8, flexDirection: 'row', flexWrap: 'wrap', alignContent: 'flex-start', gap: 10 },
  pageDots: { height: 24, flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 8 },
  pageDot: { width: 7, height: 7, borderRadius: 4, backgroundColor: '#46576e' },
  activePageDot: { backgroundColor: '#90b8ff' },
  tabText: { color: '#aebed0', fontWeight: '600', fontSize: 13 },
  selectedText: { color: '#dceaff' },
  tile: { height: 100, padding: 7, borderWidth: 1, borderRadius: 15, alignItems: 'center', justifyContent: 'center' },
  tileIcon: { width: 43, height: 43, borderRadius: 12, alignItems: 'center', justifyContent: 'center', marginBottom: 7 },
  realIcon: { width: 34, height: 34 },
  tileLabel: { color: '#edf4ff', fontSize: 14, fontWeight: '700', textAlign: 'center' },
  tileDetail: { color: '#c0cddd', fontSize: 10, maxWidth: '100%' },
  empty: { flex: 1, alignItems: 'center', justifyContent: 'center', gap: 8 },
  emptyTitle: { color: '#e5edf8', fontSize: 18, fontWeight: '700' },
  notice: { position: 'absolute', bottom: 12, alignSelf: 'center', backgroundColor: '#3d3441', padding: 10, borderRadius: 10 },
  noticeText: { color: '#fff', fontSize: 13 },
  overlay: { flex: 1, backgroundColor: '#0009', alignItems: 'center', justifyContent: 'center' },
  dialog: { width: '75%', maxWidth: 480, maxHeight: '94%', backgroundColor: '#1c2635', borderRadius: 18, padding: 20 },
  dialogTitle: { color: '#edf4ff', fontSize: 20, fontWeight: '700' },
  dialogText: { color: '#aebed0', fontSize: 13, marginTop: 4 },
  modeOptions: { flexDirection: 'row', gap: 7, marginVertical: 12 },
  modeOption: { flex: 1, alignItems: 'center', justifyContent: 'center', gap: 4, padding: 8,
    borderRadius: 10, borderWidth: 1, borderColor: '#394b62', backgroundColor: '#141e2c' },
  modeSelected: { backgroundColor: '#30496b', borderColor: '#90b8ff' },
  modeLabel: { color: '#aebed0', fontSize: 12, fontWeight: '700', textAlign: 'center' },
  serverOption: { paddingVertical: 8 },
  errorText: { color: '#ff9eaa', fontSize: 13, marginTop: 8 },
  input: { color: '#edf4ff', backgroundColor: '#111a27', borderWidth: 1, borderColor: '#3a4b62', borderRadius: 10, paddingHorizontal: 12, paddingVertical: 8, marginTop: 12 },
  dialogActions: { flexDirection: 'row', justifyContent: 'flex-end', gap: 10, marginTop: 12 },
  cancel: { padding: 10 },
  save: { paddingHorizontal: 20, paddingVertical: 9, borderRadius: 10, backgroundColor: '#416ba5' },
  saveText: { color: '#fff', fontWeight: '700' },
});
