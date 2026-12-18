import React, { useEffect, useRef, useState } from 'react';
import {
  ActivityIndicator, Modal, Pressable, ScrollView, StyleSheet, Text,
  TextInput, useWindowDimensions, View, StatusBar,
  Platform,
} from 'react-native';
import { MaterialCommunityIcons } from '@expo/vector-icons';
import AsyncStorage from '@react-native-async-storage/async-storage';
import * as Haptics from 'expo-haptics';
import { useKeepAwake } from 'expo-keep-awake';
import * as NavigationBar from 'expo-navigation-bar';
import * as ScreenOrientation from 'expo-screen-orientation';

type Button = {
  id: string; label: string; icon: string; color: string; category?: string;
  action: { type: string; target?: string };
};
type Config = { categories?: string[]; buttons: Button[]; audioDevices: string[] };
type AudioState = { micMuted: boolean | null; soundMuted: boolean | null; output: string | null };
type Metrics = {
  cpu: number; gpu: number | null; ramUsed: number; ramTotal: number; temp: number | null;
};
const DEFAULT_ADDRESS = '192.168.1.100:3001';
const STORAGE_KEY = 'stream-flow-address';

function Icon({ name, size = 22, color = '#dce6f4' }: { name: string; size?: number; color?: string }) {
  return <MaterialCommunityIcons name={name as React.ComponentProps<typeof MaterialCommunityIcons>['name']} size={size} color={color} />;
}

export default function App() {
  useKeepAwake();
  const { width } = useWindowDimensions();
  const [address, setAddress] = useState('');
  const [draft, setDraft] = useState('');
  const [settings, setSettings] = useState(false);
  const [config, setConfig] = useState<Config | null>(null);
  const [category, setCategory] = useState('');
  const [connected, setConnected] = useState(false);
  const [audio, setAudio] = useState<AudioState | null>(null);
  const [metrics, setMetrics] = useState<Metrics | null>(null);
  const [notice, setNotice] = useState('');
  const [busy, setBusy] = useState<string | null>(null);
  const noticeTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  useEffect(() => {
    if (Platform.OS === 'android') {
      NavigationBar.setBehaviorAsync('overlay-swipe');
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
    AsyncStorage.getItem(STORAGE_KEY).then(saved => {
      setAddress(saved || DEFAULT_ADDRESS);
      if (!saved) { setDraft(DEFAULT_ADDRESS); setSettings(true); }
    }).catch(() => { setAddress(DEFAULT_ADDRESS); });
    return () => { if (noticeTimer.current) clearTimeout(noticeTimer.current); };
  }, []);

  useEffect(() => {
    if (!address) return;
    let stopped = false;
    let socket: WebSocket | null = null;
    let retry: ReturnType<typeof setTimeout> | undefined;
    const base = 'http://' + address;
    setConnected(false);
    setConfig(null);
    setAudio(null);
    setMetrics(null);
    setCategory('');
    function connect() {
      if (stopped) return;
      socket = new WebSocket('ws://' + address + '/ws');
      socket.onopen = async () => {
        if (stopped) return;
        try {
          const response = await fetch(base + '/api/config');
          if (!response.ok) throw new Error('Config unavailable');
          const data: Config = await response.json();
          if (stopped) return;
          setConfig(data);
          setCategory(data.categories?.[0] || '');
          setConnected(true);
        } catch {
          socket?.close();
        }
      };
      socket.onmessage = event => {
        if (stopped) return;
        try {
          const message = JSON.parse(String(event.data));
          if (message.type === 'audio') setAudio(message.data);
          if (message.type === 'metrics') setMetrics(message.data);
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
  }, [address]);

  async function saveAddress() {
    const value = draft.trim().replace(/^https?:\/\//, '').replace(/\/$/, '');
    if (!/^[a-zA-Z0-9.-]+(:\d{1,5})?$/.test(value)) {
      notify('Enter a PC address such as 192.168.1.10:3001');
      return;
    }
    const normalized = value.includes(':') ? value : value + ':3001';
    await AsyncStorage.setItem(STORAGE_KEY, normalized);
    setAddress(normalized);
    setSettings(false);
  }
  async function pressButton(button: Button) {
    if (!connected || busy) return;
    Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Light).catch(() => {});
    setBusy(button.id);
    try {
      const response = await fetch('http://' + address + '/api/actions/' + encodeURIComponent(button.id), { method: 'POST' });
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
  const categories = config?.categories || [];
  const visible = config?.buttons.filter(b => !categories.length || b.category === category) || [];
  const columns = Math.max(2, Math.min(6, Math.floor((width - 32) / 135)));

  return (
    <View style={styles.screen}>
      <StatusBar hidden />
      <View style={styles.top}>
        <View style={styles.brand}>
          <View style={styles.brandIcon}><Icon name="view-grid" color="#90b8ff" size={23} /></View>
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
          <Pressable accessibilityLabel="Settings" onPress={() => { setDraft(address || DEFAULT_ADDRESS); setSettings(true); }} style={styles.settingsButton}>
            <Icon name="cog-outline" size={23} />
          </Pressable>
        </View>
      </View>
      {categories.length > 0 && <View style={styles.tabs}>
        {categories.map(c => <Pressable key={c} onPress={() => setCategory(c)} style={[styles.tab, c === category && styles.selectedTab]}>
          <Text style={[styles.tabText, c === category && styles.selectedText]}>{c}</Text>
        </Pressable>)}
      </View>}
      {config ? <ScrollView contentContainerStyle={styles.grid}>
        {visible.map(button => {
          const muted = isMuted(button);
          return <Pressable key={button.id} accessibilityRole="button" disabled={!connected || !!busy}
            onPress={() => pressButton(button)}
            style={({ pressed }) => [styles.tile, {
              width: (width - 32 - (columns - 1) * 10) / columns,
              backgroundColor: muted ? '#692c36' : '#1c2635',
              borderColor: muted ? '#ef6473' : '#344257',
              opacity: pressed ? 0.72 : 1,
            }]}>
            <View style={[styles.tileIcon, { backgroundColor: muted ? '#a33d4b' : button.color }]}>
              <Icon name={button.icon} size={29} color="#ffffff" />
            </View>
            <Text style={styles.tileLabel}>{button.label}</Text>
            {button.action.type === 'audioCycle' && audio?.output && <Text numberOfLines={1} style={styles.tileDetail}>{audio.output}</Text>}
            {muted && <Text style={styles.tileDetail}>Muted</Text>}
          </Pressable>;
        })}
      </ScrollView> : <View style={styles.empty}>
        <ActivityIndicator color="#90b8ff" />
        <Text style={styles.emptyTitle}>Waiting for PC</Text>
        <Text style={styles.subtle}>{address || 'Loading settings'}</Text>
      </View>}
      {!!notice && <View style={styles.notice}><Text style={styles.noticeText}>{notice}</Text></View>}
      <Modal visible={settings} transparent animationType="fade" onRequestClose={() => setSettings(false)}>
        <View style={styles.overlay}>
          <View style={styles.dialog}>
            <Text style={styles.dialogTitle}>Server settings</Text>
            <Text style={styles.dialogText}>Enter the Windows PC address and port.</Text>
            <TextInput value={draft} onChangeText={setDraft} autoCapitalize="none" autoCorrect={false}
              placeholder="192.168.1.10:3001" placeholderTextColor="#718096" style={styles.input} />
            <View style={styles.dialogActions}>
              <Pressable onPress={() => setSettings(false)} style={styles.cancel}><Text style={styles.tabText}>Cancel</Text></Pressable>
              <Pressable onPress={() => { saveAddress().catch(() => notify('Could not save settings')); }} style={styles.save}>
                <Text style={styles.saveText}>Save</Text>
              </Pressable>
            </View>
          </View>
        </View>
      </Modal>
    </View>
  );
}

function Stat({ label, value }: { label: string; value: string }) {
  return <View style={styles.stat}><Text style={styles.statLabel}>{label}</Text><Text style={styles.statValue}>{value}</Text></View>;
}

const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: '#101722' },
  top: { minHeight: 65, paddingHorizontal: 16, paddingVertical: 8, flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', borderBottomWidth: 1, borderColor: '#283548' },
  brand: { flexDirection: 'row', alignItems: 'center', gap: 9 },
  brandIcon: { width: 36, height: 36, borderRadius: 10, backgroundColor: '#23344d', alignItems: 'center', justifyContent: 'center' },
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
  tabs: { flexDirection: 'row', paddingHorizontal: 16, paddingVertical: 8, gap: 8 },
  tab: { paddingHorizontal: 13, paddingVertical: 7, borderRadius: 16, backgroundColor: '#1b2635' },
  selectedTab: { backgroundColor: '#30496b' },
  tabText: { color: '#aebed0', fontWeight: '600', fontSize: 13 },
  selectedText: { color: '#dceaff' },
  grid: { padding: 16, paddingTop: 6, flexDirection: 'row', flexWrap: 'wrap', gap: 10 },
  tile: { minHeight: 100, padding: 10, borderWidth: 1, borderRadius: 15, alignItems: 'center', justifyContent: 'center' },
  tileIcon: { width: 43, height: 43, borderRadius: 12, alignItems: 'center', justifyContent: 'center', marginBottom: 7 },
  tileLabel: { color: '#edf4ff', fontSize: 14, fontWeight: '700', textAlign: 'center' },
  tileDetail: { color: '#c0cddd', fontSize: 10, maxWidth: '100%' },
  empty: { flex: 1, alignItems: 'center', justifyContent: 'center', gap: 8 },
  emptyTitle: { color: '#e5edf8', fontSize: 18, fontWeight: '700' },
  notice: { position: 'absolute', bottom: 12, alignSelf: 'center', backgroundColor: '#3d3441', padding: 10, borderRadius: 10 },
  noticeText: { color: '#fff', fontSize: 13 },
  overlay: { flex: 1, backgroundColor: '#0009', alignItems: 'center', justifyContent: 'center' },
  dialog: { width: '65%', maxWidth: 420, backgroundColor: '#1c2635', borderRadius: 18, padding: 20 },
  dialogTitle: { color: '#edf4ff', fontSize: 20, fontWeight: '700' },
  dialogText: { color: '#aebed0', fontSize: 13, marginTop: 4 },
  input: { color: '#edf4ff', backgroundColor: '#111a27', borderWidth: 1, borderColor: '#3a4b62', borderRadius: 10, paddingHorizontal: 12, paddingVertical: 8, marginTop: 12 },
  dialogActions: { flexDirection: 'row', justifyContent: 'flex-end', gap: 10, marginTop: 12 },
  cancel: { padding: 10 },
  save: { paddingHorizontal: 20, paddingVertical: 9, borderRadius: 10, backgroundColor: '#416ba5' },
  saveText: { color: '#fff', fontWeight: '700' },
});
