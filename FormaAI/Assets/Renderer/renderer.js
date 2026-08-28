import * as THREE from 'three';
import { OrbitControls } from './vendor/OrbitControls.js';
import { GLTFExporter } from './vendor/GLTFExporter.js';

const viewport = document.getElementById('viewport');
const scene = new THREE.Scene();
const modelRoot = new THREE.Group();
scene.add(modelRoot);

const camera = new THREE.PerspectiveCamera(42, 1, 0.01, 5000);
camera.position.set(9, 7, -11);

const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: false, preserveDrawingBuffer: true });
renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
renderer.shadowMap.enabled = true;
renderer.shadowMap.type = THREE.PCFSoftShadowMap;
renderer.outputColorSpace = THREE.SRGBColorSpace;
renderer.toneMapping = THREE.ACESFilmicToneMapping;
renderer.toneMappingExposure = 1.05;
viewport.appendChild(renderer.domElement);

const controls = new OrbitControls(camera, renderer.domElement);
controls.enableDamping = true;
controls.dampingFactor = 0.065;
controls.minDistance = 1;
controls.maxDistance = 800;
controls.target.set(0, 2, 0);

const hemisphereLight = new THREE.HemisphereLight(0xf7f8f3, 0x33413e, 2.2);
scene.add(hemisphereLight);

const keyLight = new THREE.DirectionalLight(0xffffff, 4.2);
keyLight.position.set(9, 15, -10);
keyLight.castShadow = true;
keyLight.shadow.mapSize.set(2048, 2048);
keyLight.shadow.camera.near = 0.1;
keyLight.shadow.camera.far = 80;
keyLight.shadow.camera.left = -20;
keyLight.shadow.camera.right = 20;
keyLight.shadow.camera.top = 20;
keyLight.shadow.camera.bottom = -20;
scene.add(keyLight);

const fillLight = new THREE.DirectionalLight(0xbadbd3, 1.8);
fillLight.position.set(-8, 7, 5);
scene.add(fillLight);

const ground = new THREE.Mesh(
    new THREE.PlaneGeometry(400, 400),
    new THREE.MeshStandardMaterial({ color: 0xe4e7e3, roughness: 0.94, metalness: 0 }),
);
ground.rotation.x = -Math.PI / 2;
ground.position.y = -0.015;
ground.receiveShadow = true;
scene.add(ground);

let currentDocument = { background: 'studio', showGrid: true, parts: [] };
let currentTheme = 'light';
let grid = createGrid(false);
scene.add(grid);

function createGrid(dark) {
    const helper = new THREE.GridHelper(200, 100, dark ? 0x64706c : 0x87908c, dark ? 0x333a37 : 0xc9ceca);
    helper.position.y = 0;
    helper.material.transparent = true;
    helper.material.opacity = dark ? 0.32 : 0.46;
    return helper;
}

function applyEnvironment() {
    const forceDark = currentDocument.background === 'dark';
    const forceLight = currentDocument.background === 'light';
    const dark = forceDark || (!forceLight && currentTheme === 'dark');

    scene.background = new THREE.Color(dark ? 0x171a18 : 0xf2f3f1);
    ground.material.color.setHex(dark ? 0x202522 : 0xe4e7e3);
    hemisphereLight.color.setHex(dark ? 0xd9e2dc : 0xf7f8f3);
    hemisphereLight.groundColor.setHex(dark ? 0x1a2421 : 0x33413e);

    scene.remove(grid);
    grid.geometry.dispose();
    grid.material.dispose();
    grid = createGrid(dark);
    grid.visible = currentDocument.showGrid !== false;
    scene.add(grid);

    document.documentElement.style.background = dark ? '#171a18' : '#f2f3f1';
    document.body.style.background = dark ? '#171a18' : '#f2f3f1';
}

function createGeometry(primitive) {
    switch (primitive) {
        case 'sphere':
            return new THREE.SphereGeometry(0.5, 48, 32);
        case 'cylinder':
            return new THREE.CylinderGeometry(0.5, 0.5, 1, 48);
        case 'cone':
            return new THREE.ConeGeometry(0.5, 1, 48);
        case 'torus':
            return new THREE.TorusGeometry(0.5, 0.16, 24, 64);
        case 'box':
        default:
            return new THREE.BoxGeometry(1, 1, 1, 2, 2, 2);
    }
}

function createPart(part) {
    const geometry = createGeometry(part.primitive);
    const material = new THREE.MeshStandardMaterial({
        color: new THREE.Color(part.material.color),
        metalness: part.material.metalness,
        roughness: part.material.roughness,
    });
    const mesh = new THREE.Mesh(geometry, material);

    mesh.name = part.name;
    mesh.userData.partId = part.id;
    mesh.position.set(part.position.x, part.position.y, part.position.z);
    mesh.rotation.set(
        THREE.MathUtils.degToRad(part.rotation.x),
        THREE.MathUtils.degToRad(part.rotation.y),
        THREE.MathUtils.degToRad(part.rotation.z),
    );
    mesh.scale.set(part.scale.x, part.scale.y, part.scale.z);
    mesh.visible = part.visible !== false;
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    return mesh;
}

function clearModel() {
    while (modelRoot.children.length > 0) {
        const child = modelRoot.children.pop();
        child.geometry?.dispose();
        if (Array.isArray(child.material)) {
            child.material.forEach(material => material.dispose());
        } else {
            child.material?.dispose();
        }
    }
}

function setScene(document, fit) {
    currentDocument = document;
    clearModel();
    for (const part of document.parts ?? []) {
        modelRoot.add(createPart(part));
    }

    applyEnvironment();
    if (fit) {
        fitCamera();
    }
}

function fitCamera() {
    if (modelRoot.children.length === 0) {
        controls.target.set(0, 1, 0);
        camera.position.set(8, 6, 10);
        camera.near = 0.01;
        camera.far = 5000;
        camera.updateProjectionMatrix();
        controls.update();
        return;
    }

    const bounds = new THREE.Box3().setFromObject(modelRoot);
    const sphere = bounds.getBoundingSphere(new THREE.Sphere());
    const radius = Math.max(sphere.radius, 0.75);
    const halfFov = THREE.MathUtils.degToRad(camera.fov * 0.5);
    const distance = (radius / Math.sin(halfFov)) * 1.5;
    const direction = new THREE.Vector3(1, 0.65, -1.25).normalize();

    controls.target.copy(sphere.center);
    camera.position.copy(sphere.center).addScaledVector(direction, distance);
    camera.near = Math.max(distance / 1000, 0.01);
    camera.far = Math.max(distance * 20, 100);
    camera.updateProjectionMatrix();
    controls.update();
}

function resize() {
    const renderWidth = Math.max(viewport.clientWidth, 1);
    const renderHeight = Math.max(viewport.clientHeight, 1);
    camera.aspect = renderWidth / renderHeight;
    camera.updateProjectionMatrix();
    renderer.setSize(renderWidth, renderHeight, false);
}

function arrayBufferToBase64(buffer) {
    const bytes = new Uint8Array(buffer);
    const chunkSize = 0x8000;
    let binary = '';
    for (let offset = 0; offset < bytes.length; offset += chunkSize) {
        binary += String.fromCharCode(...bytes.subarray(offset, offset + chunkSize));
    }

    return btoa(binary);
}

function exportGlb(requestId) {
    const exporter = new GLTFExporter();
    exporter.parse(
        modelRoot,
        result => {
            const data = arrayBufferToBase64(result);
            window.chrome.webview.postMessage({ type: 'glbExport', requestId, data });
        },
        error => {
            window.chrome.webview.postMessage({
                type: 'glbExport',
                requestId,
                error: error?.message ?? String(error),
            });
        },
        { binary: true, onlyVisible: true, trs: false },
    );
}

window.chrome.webview.addEventListener('message', event => {
    const message = event.data;
    switch (message.type) {
        case 'setScene':
            setScene(message.scene, message.fitCamera === true);
            break;
        case 'fitCamera':
            fitCamera();
            break;
        case 'setTheme':
            currentTheme = message.theme === 'dark' ? 'dark' : 'light';
            applyEnvironment();
            break;
        case 'exportGlb':
            exportGlb(message.requestId);
            break;
    }
});

renderer.domElement.addEventListener('dblclick', fitCamera);
new ResizeObserver(() => resize()).observe(viewport);
resize();
applyEnvironment();

function animate() {
    controls.update();
    renderer.render(scene, camera);
    requestAnimationFrame(animate);
}

animate();
window.chrome.webview.postMessage({ type: 'rendererReady' });

window.addEventListener('error', event => {
    window.chrome.webview.postMessage({ type: 'rendererError', message: event.message });
});

window.addEventListener('unhandledrejection', event => {
    window.chrome.webview.postMessage({
        type: 'rendererError',
        message: event.reason?.message ?? String(event.reason),
    });
});
